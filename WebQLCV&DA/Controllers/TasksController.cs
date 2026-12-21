using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebQLCV_DA.Data;
using WebQLCV_DA.Helpers;
using WebQLCV_DA.Models;

namespace WebQLCV_DA.Controllers
{
	public class MoveTaskRequest
	{
		public int TaskId { get; set; }
		public int TargetColumnId { get; set; }
		public List<int> OrderedTaskIds { get; set; } = new();
	}

	// Dữ liệu nhận từ AJAX khi kéo thả hoặc chỉnh ngày trực tiếp trên Lịch Deadline
	public class RescheduleTaskRequest
	{
		public int TaskId { get; set; }
		public string? StartDate { get; set; }
		public string? DueDate { get; set; }
	}

	[Authorize]
	public class TasksController : Controller
	{
		private static readonly HashSet<string> AllowedAttachmentExtensions = new(StringComparer.OrdinalIgnoreCase)
		{
			".jpg", ".jpeg", ".png", ".gif", ".webp",
			".pdf", ".doc", ".docx", ".xls", ".xlsx", ".csv", ".txt", ".zip"
		};

		private const long MaxAttachmentBytes = 10 * 1024 * 1024; // 10 MB

		private readonly AppDbContext _context;
		private readonly IWebHostEnvironment _env;

		public TasksController(AppDbContext context, IWebHostEnvironment env)
		{
			_context = context;
			_env = env;
		}

		private int GetCurrentUserId()
		{
			var idStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
			return int.TryParse(idStr, out var id) ? id : 0;
		}

		private string GetCurrentUserName() => User.Identity?.Name ?? "Ai đó";

		// Helper tạo thông báo cho 1 người dùng cụ thể; bỏ qua nếu tự thao tác lên việc của chính mình
		private void AddNotification(int? targetUserId, int actorUserId, string message, string linkUrl)
		{
			if (!targetUserId.HasValue || targetUserId.Value <= 0 || targetUserId.Value == actorUserId)
				return;

			_context.Notifications.Add(new Notification
			{
				UserId = targetUserId.Value,
				Message = message.Length > 300 ? message[..297] + "..." : message,
				LinkUrl = linkUrl
			});
		}

		// Helper ghi lại Nhật ký hoạt động (Activity Log) của công việc
		private void LogActivity(int taskItemId, int actorUserId, string actionText)
		{
			if (taskItemId <= 0 || actorUserId <= 0 || string.IsNullOrWhiteSpace(actionText))
				return;

			_context.TaskActivities.Add(new TaskActivity
			{
				TaskItemId = taskItemId,
				UserId = actorUserId,
				ActionText = actionText.Length > 400 ? actionText[..397] + "..." : actionText
			});
		}

		/// <summary>
		/// NOTE: Khi 1 công việc có cấu hình Lặp lại (Hàng ngày/tuần/tháng) vừa chuyển sang cột Hoàn thành,
		/// tự động sinh bản sao cho kỳ kế tiếp ở cột đầu tiên của dự án (chỉ sinh đúng 1 lần cho mỗi kỳ).
		/// </summary>
		private async Task<TaskItem?> SpawnNextRecurrenceIfNeededAsync(TaskItem task, BoardColumn targetCol, int actorUserId)
		{
			if (task.Recurrence == RecurrenceRule.None || task.RecurrenceGenerated)
				return null;

			if (!TaskProjectHelper.IsDoneColumn(targetCol))
				return null;

			var firstTodoCol = await _context.BoardColumns
				.Where(c => c.ProjectId == task.ProjectId)
				.OrderBy(c => c.IsCompletedColumn || c.Name == "Done" || c.Name == "Hoàn thành")
				.ThenBy(c => c.Position)
				.FirstOrDefaultAsync();

			if (firstTodoCol == null)
				return null;

			int maxPos = await _context.TaskItems
				.Where(t => t.ColumnId == firstTodoCol.Id && !t.IsArchived)
				.Select(t => (int?)t.Position)
				.MaxAsync() ?? 0;

			var todayVn = TaskProjectHelper.TodayVietnam();
			DateTime nextDue = TaskProjectHelper.CalculateNextRecurringDate(task.DueDate, task.Recurrence, todayVn);
			DateTime? nextStart = null;
			if (task.StartDate.HasValue && task.DueDate.HasValue)
			{
				int spanDays = (task.DueDate.Value.Date - task.StartDate.Value.Date).Days;
				nextStart = nextDue.AddDays(-Math.Max(0, spanDays));
			}

			task.RecurrenceGenerated = true;

			var nextTask = new TaskItem
			{
				ProjectId = task.ProjectId,
				ColumnId = firstTodoCol.Id,
				CreatedById = actorUserId,
				AssigneeId = task.AssigneeId,
				Title = task.Title,
				Description = task.Description,
				Priority = task.Priority,
				StartDate = nextStart,
				DueDate = nextDue,
				Recurrence = task.Recurrence,
				RecurrenceGenerated = false,
				EstimatedCost = task.EstimatedCost,
				Position = maxPos + 1
			};

			_context.TaskItems.Add(nextTask);
			await _context.SaveChangesAsync();

			var existingLabels = await _context.TaskLabels
				.Where(tl => tl.TaskItemId == task.Id)
				.ToListAsync();
			foreach (var tl in existingLabels)
			{
				_context.TaskLabels.Add(new TaskLabel { TaskItemId = nextTask.Id, LabelId = tl.LabelId });
			}

			var existingSubs = await _context.TaskSubtasks
				.Where(s => s.TaskItemId == task.Id)
				.OrderBy(s => s.Position)
				.ToListAsync();
			foreach (var sub in existingSubs)
			{
				_context.TaskSubtasks.Add(new TaskSubtask
				{
					TaskItemId = nextTask.Id,
					Title = sub.Title,
					IsDone = false,
					Position = sub.Position
				});
			}

			LogActivity(nextTask.Id, actorUserId, $"Tự động tạo kỳ tiếp theo ({TaskProjectHelper.GetRecurrenceLabel(task.Recurrence)}) hạn {nextDue:dd/MM/yyyy}.");
			return nextTask;
		}

		private async Task<(Project? project, ProjectRole? role)> GetProjectRoleAsync(int projectId, int userId)
		{
			var project = await _context.Projects
				.Include(p => p.Members)
				.FirstOrDefaultAsync(p => p.Id == projectId);

			if (project == null) return (null, null);

			var wsMember = await _context.WorkspaceMembers
				.FirstOrDefaultAsync(wm => wm.WorkspaceId == project.WorkspaceId && wm.UserId == userId);

			if (wsMember == null) return (project, null);

			var projMember = project.Members.FirstOrDefault(m => m.UserId == userId);
			if (projMember != null) return (project, projMember.Role);

			if (project.IsPrivate) return (project, null);

			var role = wsMember.Role switch
			{
				WorkspaceRole.Owner or WorkspaceRole.Admin => ProjectRole.PM,
				WorkspaceRole.Member => ProjectRole.Member,
				_ => ProjectRole.Viewer
			};
			return (project, role);
		}

		// --- TÍNH NĂNG ĐỜI SỐNG: TẠO NHANH CÔNG VIỆC MỌI NƠI (GLOBAL QUICK CAPTURE) ---

		/// <summary>
		/// Trả về danh sách các Dự án mà người dùng có quyền thêm việc cho Modal "+ Thêm việc nhanh" trên thanh Topbar.
		/// </summary>
		[HttpGet]
		public async Task<IActionResult> QuickCaptureTargets()
		{
			var userId = GetCurrentUserId();
			var projects = await _context.Projects
				.AsNoTracking()
				.Where(p => p.Workspace != null &&
							p.Workspace.Members.Any(wm => wm.UserId == userId && wm.Role != WorkspaceRole.Guest) &&
							(!p.IsPrivate || p.Members.Any(pm => pm.UserId == userId && pm.Role != ProjectRole.Viewer)))
				.Include(p => p.Workspace)
				.OrderByDescending(p => p.Workspace!.IsPersonal)
				.ThenBy(p => p.Name)
				.Select(p => new
				{
					p.Id,
					Name = $"{p.Name} ({p.Workspace!.Name})"
				})
				.ToListAsync();

			return Json(new { projects });
		}

		/// <summary>
		/// Lưu nhanh 1 công việc từ bất kỳ trang nào chỉ trong 3 giây.
		/// Nếu người dùng chưa chọn Dự án (hoặc tài khoản mới tinh chưa có Workspace), hệ thống tự khởi tạo
		/// "Không gian cá nhân" -> "Hộp thư việc cá nhân" để cất việc ngay lập tức, không làm đứt mạch suy nghĩ.
		/// </summary>
		[HttpPost]
		[ValidateAntiForgeryToken]
		public async Task<IActionResult> QuickCapture(
			string title,
			int? projectId,
			DateTime? dueDate,
			TaskPriority priority = TaskPriority.Medium,
			RecurrenceRule recurrence = RecurrenceRule.None,
			decimal? estimatedCost = null,
			string? returnUrl = null)
		{
			var userId = GetCurrentUserId();
			if (string.IsNullOrWhiteSpace(title))
			{
				TempData["Error"] = "Vui lòng nhập nội dung công việc.";
				return RedirectAfterQuickCapture(returnUrl);
			}

			Project? targetProject = null;
			if (projectId.HasValue && projectId.Value > 0)
			{
				var (proj, role) = await GetProjectRoleAsync(projectId.Value, userId);
				if (proj != null && role.HasValue && role.Value != ProjectRole.Viewer)
				{
					targetProject = proj;
				}
			}

			// Tự động lấy hoặc tạo "Hộp thư việc cá nhân" nếu chưa chọn dự án
			targetProject ??= await EnsurePersonalInboxProjectAsync(userId);

			var targetColumn = await _context.BoardColumns
				.Where(c => c.ProjectId == targetProject.Id)
				.OrderBy(c => c.IsCompletedColumn)
				.ThenBy(c => c.Position)
				.FirstOrDefaultAsync();

			if (targetColumn == null)
			{
				targetColumn = new BoardColumn
				{
					ProjectId = targetProject.Id,
					Name = "Cần làm",
					Color = "#64748b",
					Position = 1
				};
				_context.BoardColumns.Add(targetColumn);
				await _context.SaveChangesAsync();
			}

			int maxPos = await _context.TaskItems
				.Where(t => t.ColumnId == targetColumn.Id && !t.IsArchived)
				.Select(t => (int?)t.Position)
				.MaxAsync() ?? 0;

			var newTask = new TaskItem
			{
				ProjectId = targetProject.Id,
				ColumnId = targetColumn.Id,
				CreatedById = userId,
				AssigneeId = userId,
				Title = title.Trim(),
				Priority = priority,
				DueDate = dueDate,
				Recurrence = recurrence,
				EstimatedCost = estimatedCost,
				Position = maxPos + 1
			};

			_context.TaskItems.Add(newTask);
			await _context.SaveChangesAsync();

			LogActivity(newTask.Id, userId, "Đã tạo nhanh công việc.");
			await _context.SaveChangesAsync();

			TempData["Success"] = $"Đã thêm việc \"{newTask.Title}\" vào dự án {targetProject.Name}.";
			return RedirectAfterQuickCapture(returnUrl);
		}

		private IActionResult RedirectAfterQuickCapture(string? returnUrl)
		{
			if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
				return Redirect(returnUrl);
			return RedirectToAction(nameof(MyTasks));
		}

		private async Task<Project> EnsurePersonalInboxProjectAsync(int userId)
		{
			var personalWs = await _context.Workspaces
				.Include(w => w.Projects)
				.FirstOrDefaultAsync(w => w.OwnerId == userId && w.IsPersonal);

			if (personalWs == null)
			{
				personalWs = new Workspace
				{
					Name = "Cá nhân & Đời sống",
					Description = "Không gian tự động lưu các việc cá nhân hằng ngày của bạn.",
					OwnerId = userId,
					IsPersonal = true,
					InviteCode = Guid.NewGuid().ToString("N")[..8].ToUpper()
				};
				_context.Workspaces.Add(personalWs);
				await _context.SaveChangesAsync();

				_context.WorkspaceMembers.Add(new WorkspaceMember
				{
					WorkspaceId = personalWs.Id,
					UserId = userId,
					Role = WorkspaceRole.Owner
				});
				await _context.SaveChangesAsync();
			}

			var inboxProj = personalWs.Projects.FirstOrDefault();
			if (inboxProj == null)
			{
				inboxProj = new Project
				{
					WorkspaceId = personalWs.Id,
					CreatedById = userId,
					Name = "Việc cá nhân hằng ngày",
					Description = "Hộp thư ghi nhanh việc cần làm, hóa đơn, mua sắm cá nhân.",
					IsPrivate = true,
					Status = ProjectStatus.Active
				};
				_context.Projects.Add(inboxProj);
				await _context.SaveChangesAsync();

				_context.ProjectMembers.Add(new ProjectMember
				{
					ProjectId = inboxProj.Id,
					UserId = userId,
					Role = ProjectRole.PM
				});

				_context.BoardColumns.AddRange(
					new BoardColumn { ProjectId = inboxProj.Id, Name = "Cần làm", Color = "#64748b", Position = 1, IsCompletedColumn = false },
					new BoardColumn { ProjectId = inboxProj.Id, Name = "Đang làm", Color = "#2563eb", Position = 2, IsCompletedColumn = false },
					new BoardColumn { ProjectId = inboxProj.Id, Name = "Hoàn thành", Color = "#198754", Position = 3, IsCompletedColumn = true }
				);
				await _context.SaveChangesAsync();
			}

			return inboxProj;
		}

		// Tạo nhanh Task ngay trên cột Kanban
		[HttpPost]
		[ValidateAntiForgeryToken]
		public async Task<IActionResult> QuickCreate(int projectId, int columnId, string title)
		{
			var userId = GetCurrentUserId();
			var (project, role) = await GetProjectRoleAsync(projectId, userId);

			if (project == null) return NotFound();
			if (role == null || role == ProjectRole.Viewer) return Forbid();

			var colExists = await _context.BoardColumns.AnyAsync(c => c.Id == columnId && c.ProjectId == projectId);
			if (!colExists) return BadRequest();

			if (string.IsNullOrWhiteSpace(title))
			{
				TempData["Error"] = "Vui lòng nhập tiêu đề công việc.";
				return RedirectToAction("Board", "Projects", new { id = projectId });
			}

			int maxPos = await _context.TaskItems
				.Where(t => t.ColumnId == columnId && !t.IsArchived)
				.Select(t => (int?)t.Position)
				.MaxAsync() ?? 0;

			var task = new TaskItem
			{
				ProjectId = projectId,
				ColumnId = columnId,
				CreatedById = userId,
				Title = title.Trim(),
				Position = maxPos + 1
			};
			_context.TaskItems.Add(task);
			await _context.SaveChangesAsync();

			LogActivity(task.Id, userId, "Đã tạo công việc trên bảng Kanban.");
			await _context.SaveChangesAsync();

			return RedirectToAction("Board", "Projects", new { id = projectId });
		}

		// Xem & Sửa chi tiết Task (Hỗ trợ cả trang đầy đủ lẫn chế độ Drawer trượt ngang ?modal=true trên Kanban)
		[HttpGet]
		public async Task<IActionResult> Details(int id, bool modal = false)
		{
			var userId = GetCurrentUserId();
			var task = await _context.TaskItems
				.Include(t => t.Project)
					.ThenInclude(p => p!.Columns)
				.Include(t => t.Project)
					.ThenInclude(p => p!.Labels)
				.Include(t => t.CreatedBy)
				.Include(t => t.Assignee)
				.Include(t => t.TaskLabels)
				.Include(t => t.Subtasks.OrderBy(s => s.Position))
				.Include(t => t.Attachments.OrderByDescending(a => a.CreatedAt))
					.ThenInclude(a => a.UploadedBy)
				.Include(t => t.Activities.OrderByDescending(ac => ac.CreatedAt))
					.ThenInclude(ac => ac.User)
				.Include(t => t.Comments.OrderByDescending(c => c.CreatedAt))
					.ThenInclude(c => c.User)
				.FirstOrDefaultAsync(t => t.Id == id);

			if (task == null) return NotFound();

			var (project, role) = await GetProjectRoleAsync(task.ProjectId, userId);
			if (project == null || role == null) return Forbid();

			List<User> assignableUsers;
			if (project.IsPrivate)
			{
				assignableUsers = await _context.ProjectMembers
					.Where(pm => pm.ProjectId == project.Id && pm.Role != ProjectRole.Viewer)
					.Select(pm => pm.User!)
					.ToListAsync();
			}
			else
			{
				assignableUsers = await _context.WorkspaceMembers
					.Where(wm => wm.WorkspaceId == project.WorkspaceId && wm.Role != WorkspaceRole.Guest)
					.Select(wm => wm.User!)
					.ToListAsync();
			}

			ViewBag.EffectiveRole = role.Value;
			ViewBag.CurrentUserId = userId;
			ViewBag.AssignableUsers = assignableUsers.OrderBy(u => u.FullName).ToList();
			ViewBag.IsModal = modal;
			return View(task);
		}

		// Lưu chỉnh sửa chi tiết Task
		[HttpPost]
		[ValidateAntiForgeryToken]
		public async Task<IActionResult> Edit(
			int id,
			string title,
			string? description,
			int columnId,
			TaskPriority priority,
			int? assigneeId,
			DateTime? startDate,
			DateTime? dueDate,
			RecurrenceRule recurrence,
			decimal? estimatedCost,
			decimal? actualCost,
			List<int>? selectedLabelIds,
			bool returnToBoard = false)
		{
			var userId = GetCurrentUserId();
			var task = await _context.TaskItems
				.Include(t => t.TaskLabels)
				.Include(t => t.Column)
				.FirstOrDefaultAsync(t => t.Id == id);

			if (task == null) return NotFound();

			var (project, role) = await GetProjectRoleAsync(task.ProjectId, userId);
			if (project == null || role == null || role == ProjectRole.Viewer) return Forbid();

			if (string.IsNullOrWhiteSpace(title))
			{
				TempData["Error"] = "Tiêu đề công việc không được để trống.";
				return returnToBoard
					? RedirectToAction("Board", "Projects", new { id = task.ProjectId })
					: RedirectToAction(nameof(Details), new { id });
			}

			if (startDate.HasValue && dueDate.HasValue && dueDate.Value.Date < startDate.Value.Date)
			{
				TempData["Error"] = "Hạn chót phải lớn hơn hoặc bằng ngày bắt đầu.";
				return returnToBoard
					? RedirectToAction("Board", "Projects", new { id = task.ProjectId })
					: RedirectToAction(nameof(Details), new { id });
			}

			var targetCol = await _context.BoardColumns
				.FirstOrDefaultAsync(c => c.Id == columnId && c.ProjectId == task.ProjectId);
			if (targetCol == null) return BadRequest();

			var oldAssigneeId = task.AssigneeId;
			var oldColumnId = task.ColumnId;
			var oldColumnName = task.Column?.Name ?? "";
			var oldDue = task.DueDate;

			if (columnId != task.ColumnId)
			{
				int maxPos = await _context.TaskItems
					.Where(t => t.ColumnId == columnId && !t.IsArchived)
					.Select(t => (int?)t.Position)
					.MaxAsync() ?? 0;
				task.ColumnId = columnId;
				task.Position = maxPos + 1;
			}

			task.Title = title.Trim();
			task.Description = description?.Trim();
			task.Priority = priority;
			task.AssigneeId = assigneeId;
			task.StartDate = startDate;
			task.DueDate = dueDate;
			task.Recurrence = recurrence;
			task.EstimatedCost = estimatedCost;
			task.ActualCost = actualCost;
			task.UpdatedAt = DateTime.UtcNow;

			var actorName = GetCurrentUserName();
			var taskUrl = $"/Tasks/Details/{task.Id}";
			var changes = new List<string>();

			if (columnId != oldColumnId)
				changes.Add($"chuyển cột \"{oldColumnName}\" → \"{targetCol.Name}\"");
			if (dueDate?.Date != oldDue?.Date)
				changes.Add($"cập nhật hạn chót thành {(dueDate.HasValue ? dueDate.Value.ToString("dd/MM/yyyy") : "chưa đặt")}");

			LogActivity(task.Id, userId, changes.Count > 0
				? $"Đã cập nhật công việc ({string.Join(", ", changes)})."
				: "Đã cập nhật thông tin chi tiết công việc.");

			if (assigneeId.HasValue && assigneeId != oldAssigneeId)
			{
				AddNotification(assigneeId, userId, $"{actorName} đã giao công việc \"{task.Title}\" cho bạn.", taskUrl);
			}
			else if (columnId != oldColumnId)
			{
				AddNotification(task.AssigneeId, userId, $"{actorName} đã chuyển \"{task.Title}\" sang cột \"{targetCol.Name}\".", taskUrl);
			}

			_context.TaskLabels.RemoveRange(task.TaskLabels);
			if (selectedLabelIds != null && selectedLabelIds.Any())
			{
				var validLabelIds = await _context.Labels
					.Where(l => l.ProjectId == task.ProjectId && selectedLabelIds.Contains(l.Id))
					.Select(l => l.Id)
					.ToListAsync();

				foreach (var lblId in validLabelIds)
				{
					_context.TaskLabels.Add(new TaskLabel { TaskItemId = task.Id, LabelId = lblId });
				}
			}

			await _context.SaveChangesAsync();

			// Nếu công việc có chu kỳ lặp lại và vừa chuyển sang cột Hoàn thành -> sinh kỳ tiếp theo
			if (columnId != oldColumnId)
			{
				var spawned = await SpawnNextRecurrenceIfNeededAsync(task, targetCol, userId);
				if (spawned != null)
				{
					await _context.SaveChangesAsync();
					TempData["Success"] = $"Đã hoàn thành và tự động tạo kỳ tiếp theo hạn {spawned.DueDate:dd/MM/yyyy}.";
					return returnToBoard
						? RedirectToAction("Board", "Projects", new { id = task.ProjectId })
						: RedirectToAction(nameof(Details), new { id });
				}
			}

			TempData["Success"] = "Đã cập nhật công việc.";
			return returnToBoard
				? RedirectToAction("Board", "Projects", new { id = task.ProjectId })
				: RedirectToAction(nameof(Details), new { id });
		}

		// API Kéo-Thả (Drag & Drop) cập nhật cột & thứ tự thẻ
		[HttpPost]
		[ValidateAntiForgeryToken]
		public async Task<IActionResult> Move([FromBody] MoveTaskRequest req)
		{
			var userId = GetCurrentUserId();
			var task = await _context.TaskItems
				.Include(t => t.Column)
				.FirstOrDefaultAsync(t => t.Id == req.TaskId);
			if (task == null) return NotFound();

			var (_, role) = await GetProjectRoleAsync(task.ProjectId, userId);
			if (role == null || role == ProjectRole.Viewer) return Forbid();

			var targetCol = await _context.BoardColumns
				.FirstOrDefaultAsync(c => c.Id == req.TargetColumnId && c.ProjectId == task.ProjectId);
			if (targetCol == null) return BadRequest();

			var oldColumnId = task.ColumnId;
			var oldColName = task.Column?.Name ?? "";
			task.ColumnId = req.TargetColumnId;
			task.UpdatedAt = DateTime.UtcNow;

			if (oldColumnId != req.TargetColumnId)
			{
				AddNotification(
					task.AssigneeId,
					userId,
					$"{GetCurrentUserName()} đã chuyển \"{task.Title}\" sang cột \"{targetCol.Name}\".",
					$"/Tasks/Details/{task.Id}");

				LogActivity(task.Id, userId, $"Đã kéo thẻ từ cột \"{oldColName}\" sang \"{targetCol.Name}\".");
			}

			if (req.OrderedTaskIds.Any())
			{
				var tasksInProject = await _context.TaskItems
					.Where(t => t.ProjectId == task.ProjectId && req.OrderedTaskIds.Contains(t.Id))
					.ToListAsync();

				for (int i = 0; i < req.OrderedTaskIds.Count; i++)
				{
					var item = tasksInProject.FirstOrDefault(t => t.Id == req.OrderedTaskIds[i]);
					if (item != null)
					{
						item.ColumnId = req.TargetColumnId;
						item.Position = i + 1;
					}
				}
			}

			await _context.SaveChangesAsync();

			bool spawnedRecurring = false;
			if (oldColumnId != req.TargetColumnId)
			{
				var spawned = await SpawnNextRecurrenceIfNeededAsync(task, targetCol, userId);
				if (spawned != null)
				{
					await _context.SaveChangesAsync();
					spawnedRecurring = true;
				}
			}

			return Ok(new { success = true, spawnedRecurring });
		}

		// --- ĐÍNH KÈM HÌNH ẢNH / TÀI LIỆU TRONG TASK ---

		[HttpPost]
		[ValidateAntiForgeryToken]
		public async Task<IActionResult> UploadAttachment(int taskId, IFormFile? file)
		{
			var userId = GetCurrentUserId();
			var task = await _context.TaskItems.FirstOrDefaultAsync(t => t.Id == taskId);
			if (task == null) return NotFound();

			var (_, role) = await GetProjectRoleAsync(task.ProjectId, userId);
			if (role == null || role == ProjectRole.Viewer) return Forbid();

			if (file == null || file.Length == 0)
			{
				TempData["Error"] = "Vui lòng chọn tệp để tải lên.";
				return RedirectToAction(nameof(Details), new { id = taskId });
			}

			if (file.Length > MaxAttachmentBytes)
			{
				TempData["Error"] = "Dung lượng tệp vượt quá giới hạn 10 MB.";
				return RedirectToAction(nameof(Details), new { id = taskId });
			}

			var ext = Path.GetExtension(file.FileName);
			if (string.IsNullOrWhiteSpace(ext) || !AllowedAttachmentExtensions.Contains(ext))
			{
				TempData["Error"] = "Định dạng tệp không được hỗ trợ (chỉ nhận ảnh JPG/PNG/WEBP, PDF, Word, Excel, TXT, ZIP).";
				return RedirectToAction(nameof(Details), new { id = taskId });
			}

			var uploadsDir = Path.Combine(_env.WebRootPath, "uploads", "tasks");
			Directory.CreateDirectory(uploadsDir);

			var safeStoredName = $"{Guid.NewGuid():N}{ext.ToLowerInvariant()}";
			var physicalPath = Path.Combine(uploadsDir, safeStoredName);

			await using (var stream = new FileStream(physicalPath, FileMode.Create))
			{
				await file.CopyToAsync(stream);
			}

			var cleanOriginalName = Path.GetFileName(file.FileName);
			if (cleanOriginalName.Length > 250) cleanOriginalName = cleanOriginalName[..250];

			_context.TaskAttachments.Add(new TaskAttachment
			{
				TaskItemId = taskId,
				UploadedById = userId,
				OriginalFileName = cleanOriginalName,
				FilePath = $"/uploads/tasks/{safeStoredName}",
				ContentType = file.ContentType ?? "application/octet-stream",
				FileSizeBytes = file.Length
			});

			task.UpdatedAt = DateTime.UtcNow;
			LogActivity(taskId, userId, $"Đã đính kèm tệp \"{cleanOriginalName}\".");
			await _context.SaveChangesAsync();

			TempData["Success"] = "Đã tải lên tệp đính kèm.";
			return RedirectToAction(nameof(Details), new { id = taskId });
		}

		[HttpPost]
		[ValidateAntiForgeryToken]
		public async Task<IActionResult> DeleteAttachment(int attachmentId)
		{
			var userId = GetCurrentUserId();
			var att = await _context.TaskAttachments
				.Include(a => a.TaskItem)
				.FirstOrDefaultAsync(a => a.Id == attachmentId);

			if (att == null || att.TaskItem == null) return NotFound();

			var (_, role) = await GetProjectRoleAsync(att.TaskItem.ProjectId, userId);
			if (role == null || role == ProjectRole.Viewer) return Forbid();

			if (att.UploadedById != userId && role != ProjectRole.PM) return Forbid();

			// Xóa tệp vật lý an toàn (chỉ cho phép xóa trong thư mục wwwroot/uploads/tasks)
			if (!string.IsNullOrWhiteSpace(att.FilePath) && att.FilePath.StartsWith("/uploads/tasks/", StringComparison.OrdinalIgnoreCase))
			{
				var fileNameOnly = Path.GetFileName(att.FilePath);
				var fullPath = Path.Combine(_env.WebRootPath, "uploads", "tasks", fileNameOnly);
				if (System.IO.File.Exists(fullPath))
				{
					try { System.IO.File.Delete(fullPath); } catch { /* Bỏ qua nếu file đang bị khóa tạm */ }
				}
			}

			int taskId = att.TaskItemId;
			string oldName = att.OriginalFileName;
			_context.TaskAttachments.Remove(att);
			LogActivity(taskId, userId, $"Đã xóa tệp đính kèm \"{oldName}\".");
			await _context.SaveChangesAsync();

			TempData["Success"] = "Đã xóa tệp đính kèm.";
			return RedirectToAction(nameof(Details), new { id = taskId });
		}

		// Nhân bản Task
		[HttpPost]
		[ValidateAntiForgeryToken]
		public async Task<IActionResult> Duplicate(int id)
		{
			var userId = GetCurrentUserId();
			var source = await _context.TaskItems
				.Include(t => t.TaskLabels)
				.Include(t => t.Subtasks)
				.FirstOrDefaultAsync(t => t.Id == id);

			if (source == null) return NotFound();

			var (_, role) = await GetProjectRoleAsync(source.ProjectId, userId);
			if (role == null || role == ProjectRole.Viewer) return Forbid();

			int maxPos = await _context.TaskItems
				.Where(t => t.ColumnId == source.ColumnId && !t.IsArchived)
				.Select(t => (int?)t.Position)
				.MaxAsync() ?? 0;

			var clone = new TaskItem
			{
				ProjectId = source.ProjectId,
				ColumnId = source.ColumnId,
				CreatedById = userId,
				AssigneeId = source.AssigneeId,
				Title = "Bản sao - " + source.Title,
				Description = source.Description,
				Priority = source.Priority,
				StartDate = source.StartDate,
				DueDate = source.DueDate,
				Recurrence = source.Recurrence,
				EstimatedCost = source.EstimatedCost,
				Position = maxPos + 1
			};

			_context.TaskItems.Add(clone);
			await _context.SaveChangesAsync();

			foreach (var tl in source.TaskLabels)
			{
				_context.TaskLabels.Add(new TaskLabel { TaskItemId = clone.Id, LabelId = tl.LabelId });
			}
			foreach (var sub in source.Subtasks)
			{
				_context.TaskSubtasks.Add(new TaskSubtask
				{
					TaskItemId = clone.Id,
					Title = sub.Title,
					IsDone = false,
					Position = sub.Position
				});
			}
			LogActivity(clone.Id, userId, $"Nhân bản từ công việc #{source.Id}.");
			await _context.SaveChangesAsync();

			return RedirectToAction("Board", "Projects", new { id = source.ProjectId });
		}

		// Xóa Task
		[HttpPost]
		[ValidateAntiForgeryToken]
		public async Task<IActionResult> Delete(int id)
		{
			var userId = GetCurrentUserId();
			var task = await _context.TaskItems.FirstOrDefaultAsync(t => t.Id == id);
			if (task == null) return NotFound();

			var (_, role) = await GetProjectRoleAsync(task.ProjectId, userId);
			if (role == null || role == ProjectRole.Viewer) return Forbid();

			int projectId = task.ProjectId;
			_context.TaskItems.Remove(task);
			await _context.SaveChangesAsync();

			TempData["Success"] = "Đã xóa công việc.";
			return RedirectToAction("Board", "Projects", new { id = projectId });
		}

		// Tạo Nhãn (Label) cho Project
		[HttpPost]
		[ValidateAntiForgeryToken]
		public async Task<IActionResult> CreateLabel(int projectId, int? returnTaskId, string name, string color)
		{
			var userId = GetCurrentUserId();
			var (_, role) = await GetProjectRoleAsync(projectId, userId);
			if (role == null || role == ProjectRole.Viewer) return Forbid();

			if (!string.IsNullOrWhiteSpace(name))
			{
				_context.Labels.Add(new Label
				{
					ProjectId = projectId,
					Name = name.Trim(),
					Color = string.IsNullOrWhiteSpace(color) ? "#0d6efd" : color
				});
				await _context.SaveChangesAsync();
			}

			if (returnTaskId.HasValue)
				return RedirectToAction(nameof(Details), new { id = returnTaskId.Value });

			return RedirectToAction("Board", "Projects", new { id = projectId });
		}

		// Xóa Nhãn
		[HttpPost]
		[ValidateAntiForgeryToken]
		public async Task<IActionResult> DeleteLabel(int projectId, int labelId)
		{
			var userId = GetCurrentUserId();
			var (_, role) = await GetProjectRoleAsync(projectId, userId);
			if (role != ProjectRole.PM) return Forbid();

			var label = await _context.Labels
				.Include(l => l.TaskLabels)
				.FirstOrDefaultAsync(l => l.Id == labelId && l.ProjectId == projectId);

			if (label != null)
			{
				_context.TaskLabels.RemoveRange(label.TaskLabels);
				_context.Labels.Remove(label);
				await _context.SaveChangesAsync();
			}

			return RedirectToAction("Board", "Projects", new { id = projectId });
		}

		private static bool IsDoneColumn(BoardColumn? col) => TaskProjectHelper.IsDoneColumn(col);

		// Trang Việc của tôi (My Tasks)
		[HttpGet]
		public async Task<IActionResult> MyTasks(
			string filter = "all",
			string? q = null,
			int? projectId = null,
			TaskPriority? priority = null,
			bool hideDone = false)
		{
			var userId = GetCurrentUserId();
			var today = TaskProjectHelper.TodayVietnam();

			var rawTasks = await _context.TaskItems
				.Where(t => t.AssigneeId == userId && !t.IsArchived)
				.Include(t => t.Column)
				.Include(t => t.TaskLabels)
					.ThenInclude(tl => tl.Label)
				.Include(t => t.Project)
					.ThenInclude(p => p!.Workspace)
						.ThenInclude(w => w!.Members)
				.Include(t => t.Project)
					.ThenInclude(p => p!.Members)
				.Include(t => t.Project)
					.ThenInclude(p => p!.Columns)
				.ToListAsync();

			var visibleTasks = rawTasks
				.Where(t => t.Project != null &&
							t.Project.Workspace != null &&
							t.Project.Workspace.Members.Any(wm => wm.UserId == userId) &&
							(!t.Project.IsPrivate || t.Project.Members.Any(pm => pm.UserId == userId)))
				.ToList();

			var canEditMap = new Dictionary<int, bool>();
			foreach (var proj in visibleTasks.Select(t => t.Project!).DistinctBy(p => p.Id))
			{
				var pm = proj.Members.FirstOrDefault(m => m.UserId == userId);
				if (pm != null)
				{
					canEditMap[proj.Id] = pm.Role != ProjectRole.Viewer;
				}
				else
				{
					var wm = proj.Workspace!.Members.FirstOrDefault(m => m.UserId == userId);
					canEditMap[proj.Id] = wm != null && wm.Role != WorkspaceRole.Guest;
				}
			}

			ViewBag.TotalCount = visibleTasks.Count;
			ViewBag.OverdueCount = visibleTasks.Count(t => !IsDoneColumn(t.Column) && t.DueDate.HasValue && t.DueDate.Value.Date < today);
			ViewBag.TodayCount = visibleTasks.Count(t => !IsDoneColumn(t.Column) && t.DueDate.HasValue && t.DueDate.Value.Date == today);
			ViewBag.UpcomingCount = visibleTasks.Count(t => !IsDoneColumn(t.Column) && t.DueDate.HasValue && t.DueDate.Value.Date > today);
			ViewBag.DoneCount = visibleTasks.Count(t => IsDoneColumn(t.Column));

			ViewBag.Projects = visibleTasks
				.Select(t => t.Project!)
				.DistinctBy(p => p.Id)
				.OrderBy(p => p.Name)
				.ToList();

			IEnumerable<TaskItem> query = visibleTasks;

			query = filter switch
			{
				"overdue" => query.Where(t => !IsDoneColumn(t.Column) && t.DueDate.HasValue && t.DueDate.Value.Date < today),
				"today" => query.Where(t => !IsDoneColumn(t.Column) && t.DueDate.HasValue && t.DueDate.Value.Date == today),
				"upcoming" => query.Where(t => !IsDoneColumn(t.Column) && t.DueDate.HasValue && t.DueDate.Value.Date > today),
				"nodate" => query.Where(t => !IsDoneColumn(t.Column) && !t.DueDate.HasValue),
				"done" => query.Where(t => IsDoneColumn(t.Column)),
				_ => query
			};

			if (hideDone && filter != "done")
				query = query.Where(t => !IsDoneColumn(t.Column));

			if (projectId.HasValue)
				query = query.Where(t => t.ProjectId == projectId.Value);

			if (priority.HasValue)
				query = query.Where(t => t.Priority == priority.Value);

			if (!string.IsNullOrWhiteSpace(q))
			{
				var keyword = q.Trim().ToLower();
				query = query.Where(t =>
					t.Title.ToLower().Contains(keyword) ||
					(t.Project != null && t.Project.Name.ToLower().Contains(keyword)));
			}

			var result = query
				.OrderBy(t => IsDoneColumn(t.Column))
				.ThenBy(t => t.DueDate ?? DateTime.MaxValue)
				.ThenByDescending(t => t.Priority)
				.ToList();

			ViewBag.Filter = filter;
			ViewBag.Keyword = q;
			ViewBag.ProjectId = projectId;
			ViewBag.Priority = priority;
			ViewBag.HideDone = hideDone;
			ViewBag.CanEditMap = canEditMap;

			return View(result);
		}

		// Đổi trạng thái (cột) nhanh trực tiếp từ trang My Tasks
		[HttpPost]
		[ValidateAntiForgeryToken]
		public async Task<IActionResult> QuickChangeColumn(int taskId, int columnId, string? returnUrl = null)
		{
			var userId = GetCurrentUserId();
			var task = await _context.TaskItems
				.Include(t => t.Column)
				.FirstOrDefaultAsync(t => t.Id == taskId);
			if (task == null) return NotFound();

			var (_, role) = await GetProjectRoleAsync(task.ProjectId, userId);
			if (role == null || role == ProjectRole.Viewer) return Forbid();

			var targetCol = await _context.BoardColumns
				.FirstOrDefaultAsync(c => c.Id == columnId && c.ProjectId == task.ProjectId);
			if (targetCol == null) return BadRequest();

			if (task.ColumnId != columnId)
			{
				int maxPos = await _context.TaskItems
					.Where(t => t.ColumnId == columnId && !t.IsArchived)
					.Select(t => (int?)t.Position)
					.MaxAsync() ?? 0;

				var oldName = task.Column?.Name ?? "";
				task.ColumnId = columnId;
				task.Position = maxPos + 1;
				task.UpdatedAt = DateTime.UtcNow;

				AddNotification(
					task.AssigneeId,
					userId,
					$"{GetCurrentUserName()} đã chuyển \"{task.Title}\" sang cột \"{targetCol.Name}\".",
					$"/Tasks/Details/{task.Id}");

				LogActivity(task.Id, userId, $"Đã chuyển trạng thái từ \"{oldName}\" sang \"{targetCol.Name}\".");
				await _context.SaveChangesAsync();

				var spawned = await SpawnNextRecurrenceIfNeededAsync(task, targetCol, userId);
				if (spawned != null)
				{
					await _context.SaveChangesAsync();
					TempData["Success"] = $"Đã hoàn thành '{task.Title}' và tạo kỳ tiếp theo hạn {spawned.DueDate:dd/MM/yyyy}.";
				}
				else
				{
					TempData["Success"] = $"Đã chuyển '{task.Title}' sang cột {targetCol.Name}.";
				}
			}

			if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
				return Redirect(returnUrl);

			return RedirectToAction(nameof(MyTasks));
		}

		// --- QUẢN LÝ CHECKLIST (SUBTASKS) ---

		[HttpPost]
		[ValidateAntiForgeryToken]
		public async Task<IActionResult> AddSubtask(int taskId, string title)
		{
			var userId = GetCurrentUserId();
			var task = await _context.TaskItems.FirstOrDefaultAsync(t => t.Id == taskId);
			if (task == null) return NotFound();

			var (_, role) = await GetProjectRoleAsync(task.ProjectId, userId);
			if (role == null || role == ProjectRole.Viewer) return Forbid();

			if (string.IsNullOrWhiteSpace(title))
			{
				TempData["Error"] = "Vui lòng nhập nội dung việc con.";
				return RedirectToAction(nameof(Details), new { id = taskId });
			}

			int maxPos = await _context.TaskSubtasks
				.Where(s => s.TaskItemId == taskId)
				.Select(s => (int?)s.Position)
				.MaxAsync() ?? 0;

			_context.TaskSubtasks.Add(new TaskSubtask
			{
				TaskItemId = taskId,
				Title = title.Trim(),
				IsDone = false,
				Position = maxPos + 1
			});
			task.UpdatedAt = DateTime.UtcNow;
			await _context.SaveChangesAsync();

			return RedirectToAction(nameof(Details), new { id = taskId });
		}

		[HttpPost]
		[ValidateAntiForgeryToken]
		public async Task<IActionResult> ToggleSubtask(int subtaskId)
		{
			var userId = GetCurrentUserId();
			var subtask = await _context.TaskSubtasks
				.Include(s => s.TaskItem)
				.FirstOrDefaultAsync(s => s.Id == subtaskId);
			if (subtask == null || subtask.TaskItem == null) return NotFound();

			var (_, role) = await GetProjectRoleAsync(subtask.TaskItem.ProjectId, userId);
			if (role == null || role == ProjectRole.Viewer) return Forbid();

			subtask.IsDone = !subtask.IsDone;
			subtask.TaskItem.UpdatedAt = DateTime.UtcNow;
			await _context.SaveChangesAsync();

			return RedirectToAction(nameof(Details), new { id = subtask.TaskItemId });
		}

		[HttpPost]
		[ValidateAntiForgeryToken]
		public async Task<IActionResult> DeleteSubtask(int subtaskId)
		{
			var userId = GetCurrentUserId();
			var subtask = await _context.TaskSubtasks
				.Include(s => s.TaskItem)
				.FirstOrDefaultAsync(s => s.Id == subtaskId);
			if (subtask == null || subtask.TaskItem == null) return NotFound();

			var (_, role) = await GetProjectRoleAsync(subtask.TaskItem.ProjectId, userId);
			if (role == null || role == ProjectRole.Viewer) return Forbid();

			int taskId = subtask.TaskItemId;
			_context.TaskSubtasks.Remove(subtask);
			subtask.TaskItem.UpdatedAt = DateTime.UtcNow;
			await _context.SaveChangesAsync();

			return RedirectToAction(nameof(Details), new { id = taskId });
		}

		// --- QUẢN LÝ BÌNH LUẬN (COMMENTS + NHẮC TÊN @MENTION) ---

		[HttpPost]
		[ValidateAntiForgeryToken]
		public async Task<IActionResult> AddComment(int taskId, string content)
		{
			var userId = GetCurrentUserId();
			var task = await _context.TaskItems.FirstOrDefaultAsync(t => t.Id == taskId);
			if (task == null) return NotFound();

			var (project, role) = await GetProjectRoleAsync(task.ProjectId, userId);
			if (project == null || role == null) return Forbid();

			if (string.IsNullOrWhiteSpace(content))
			{
				TempData["Error"] = "Nội dung bình luận không được để trống.";
				return RedirectToAction(nameof(Details), new { id = taskId });
			}

			var trimmed = content.Trim();
			_context.TaskComments.Add(new TaskComment
			{
				TaskItemId = taskId,
				UserId = userId,
				Content = trimmed
			});
			task.UpdatedAt = DateTime.UtcNow;

			var actorName = GetCurrentUserName();
			var taskUrl = $"/Tasks/Details/{task.Id}";
			var notifiedUsers = new HashSet<int>();

			if (task.AssigneeId.HasValue && task.AssigneeId != userId)
			{
				AddNotification(task.AssigneeId, userId, $"{actorName} đã bình luận trong \"{task.Title}\".", taskUrl);
				notifiedUsers.Add(task.AssigneeId.Value);
			}
			if (task.CreatedById != userId && !notifiedUsers.Contains(task.CreatedById))
			{
				AddNotification(task.CreatedById, userId, $"{actorName} đã bình luận trong \"{task.Title}\".", taskUrl);
				notifiedUsers.Add(task.CreatedById);
			}

			// NOTE: Phát hiện nhắc tên @email hoặc @HoTen trong nội dung bình luận để bắn chuông riêng cho đồng đội
			if (trimmed.Contains('@'))
			{
				var wsUsers = await _context.WorkspaceMembers
					.Where(wm => wm.WorkspaceId == project.WorkspaceId && wm.User != null)
					.Select(wm => wm.User!)
					.ToListAsync();

				foreach (var member in wsUsers)
				{
					if (member.Id == userId || notifiedUsers.Contains(member.Id))
						continue;

					var emailPrefix = member.Email.Split('@')[0];
					bool matched =
						trimmed.Contains("@" + member.FullName, StringComparison.OrdinalIgnoreCase) ||
						trimmed.Contains("@" + emailPrefix, StringComparison.OrdinalIgnoreCase);

					if (matched)
					{
						AddNotification(member.Id, userId, $"{actorName} đã nhắc tới bạn trong \"{task.Title}\".", taskUrl);
						notifiedUsers.Add(member.Id);
					}
				}
			}

			await _context.SaveChangesAsync();
			return RedirectToAction(nameof(Details), new { id = taskId });
		}

		[HttpPost]
		[ValidateAntiForgeryToken]
		public async Task<IActionResult> DeleteComment(int commentId)
		{
			var userId = GetCurrentUserId();
			var comment = await _context.TaskComments
				.Include(c => c.TaskItem)
				.FirstOrDefaultAsync(c => c.Id == commentId);
			if (comment == null || comment.TaskItem == null) return NotFound();

			var (_, role) = await GetProjectRoleAsync(comment.TaskItem.ProjectId, userId);
			if (role == null) return Forbid();

			if (comment.UserId != userId && role != ProjectRole.PM) return Forbid();

			int taskId = comment.TaskItemId;
			_context.TaskComments.Remove(comment);
			await _context.SaveChangesAsync();

			return RedirectToAction(nameof(Details), new { id = taskId });
		}

		// --- LỊCH DEADLINE CÁ NHÂN & DỜI NGÀY TRỰC TIẾP ---

		[HttpGet]
		public async Task<IActionResult> Calendar()
		{
			var userId = GetCurrentUserId();
			var today = TaskProjectHelper.TodayVietnam();

			var rawTasks = await _context.TaskItems
				.Where(t => t.AssigneeId == userId && !t.IsArchived)
				.Include(t => t.Column)
				.Include(t => t.Assignee)
				.Include(t => t.Subtasks)
				.Include(t => t.Project)
					.ThenInclude(p => p!.Workspace)
						.ThenInclude(w => w!.Members)
				.Include(t => t.Project)
					.ThenInclude(p => p!.Members)
				.ToListAsync();

			var visibleTasks = rawTasks
				.Where(t => TaskProjectHelper.GetEffectiveRole(t.Project, userId) != null)
				.ToList();

			var vm = new CalendarViewModel
			{
				Mode = "personal",
				PageTitle = "Lịch Deadline của tôi",
				Subtitle = "Theo dõi và kéo-thả hạn chót toàn bộ công việc được giao cho bạn",
				CanEditBoard = visibleTasks.Any(t => TaskProjectHelper.CanEditProject(t.Project, userId)),
				ProjectFilters = visibleTasks
					.Where(t => t.Project != null)
					.Select(t => t.Project!)
					.DistinctBy(p => p.Id)
					.OrderBy(p => p.Name)
					.Select(p => new CalendarFilterOption
					{
						Value = p.Id.ToString(),
						Label = p.Name
					})
					.ToList()
			};

			foreach (var t in visibleTasks)
			{
				bool canEdit = TaskProjectHelper.CanEditProject(t.Project, userId);
				if (t.StartDate.HasValue || t.DueDate.HasValue)
				{
					vm.Events.Add(TaskProjectHelper.BuildCalendarEvent(t, today, canEdit));
				}
				else
				{
					vm.UnscheduledTasks.Add(new UnscheduledTaskDto
					{
						Id = t.Id,
						Title = t.Title,
						ProjectId = t.ProjectId,
						ProjectName = t.Project?.Name ?? string.Empty,
						ColumnName = t.Column?.Name ?? string.Empty,
						Priority = t.Priority,
						AssigneeId = t.AssigneeId,
						AssigneeName = t.Assignee?.FullName ?? "Chưa giao",
						CanEdit = canEdit
					});
				}
			}

			vm.UnscheduledTasks = vm.UnscheduledTasks
				.OrderByDescending(u => u.Priority)
				.ThenBy(u => u.Title)
				.ToList();

			return View("~/Views/Shared/Calendar.cshtml", vm);
		}

		[HttpPost]
		[ValidateAntiForgeryToken]
		public async Task<IActionResult> Reschedule([FromBody] RescheduleTaskRequest request)
		{
			if (request == null || request.TaskId <= 0)
				return BadRequest(new { message = "Dữ liệu không hợp lệ." });

			var userId = GetCurrentUserId();
			var task = await _context.TaskItems
				.Include(t => t.Column)
				.FirstOrDefaultAsync(t => t.Id == request.TaskId && !t.IsArchived);

			if (task == null)
				return NotFound(new { message = "Không tìm thấy công việc." });

			var (_, role) = await GetProjectRoleAsync(task.ProjectId, userId);
			if (role == null || role == ProjectRole.Viewer)
				return StatusCode(403, new { message = "Bạn không có quyền đổi lịch công việc này." });

			static bool TryParseIsoDate(string? value, out DateTime? parsed)
			{
				parsed = null;
				if (string.IsNullOrWhiteSpace(value)) return true;
				if (DateTime.TryParseExact(value.Trim(), "yyyy-MM-dd",
					System.Globalization.CultureInfo.InvariantCulture,
					System.Globalization.DateTimeStyles.None, out var dt))
				{
					parsed = dt.Date;
					return true;
				}
				return false;
			}

			if (!TryParseIsoDate(request.StartDate, out var newStart) ||
				!TryParseIsoDate(request.DueDate, out var newDue))
			{
				return BadRequest(new { message = "Định dạng ngày không hợp lệ (cần yyyy-MM-dd)." });
			}

			if (newStart.HasValue && newDue.HasValue && newDue.Value.Date < newStart.Value.Date)
			{
				return BadRequest(new { message = "Hạn chót phải lớn hơn hoặc bằng ngày bắt đầu." });
			}

			task.StartDate = newStart;
			task.DueDate = newDue;
			task.UpdatedAt = DateTime.UtcNow;

			string dateInfo = newDue.HasValue ? newDue.Value.ToString("dd/MM/yyyy") : (newStart?.ToString("dd/MM/yyyy") ?? "chưa đặt");
			LogActivity(task.Id, userId, $"Đã dời lịch công việc sang {dateInfo}.");

			if (task.AssigneeId.HasValue && task.AssigneeId != userId)
			{
				AddNotification(
					task.AssigneeId,
					userId,
					$"{GetCurrentUserName()} đã dời lịch \"{task.Title}\" sang {dateInfo}.",
					$"/Tasks/Details/{task.Id}");
			}

			await _context.SaveChangesAsync();

			var (color, statusLabel) = TaskProjectHelper.ResolveCalendarColor(task, TaskProjectHelper.TodayVietnam());
			return Ok(new
			{
				success = true,
				startDate = task.StartDate?.ToString("yyyy-MM-dd"),
				dueDate = task.DueDate?.ToString("yyyy-MM-dd"),
				color,
				statusLabel
			});
		}
	}
}
