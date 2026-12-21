using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebQLCV_DA.Data;
using WebQLCV_DA.Helpers;
using WebQLCV_DA.Models;

namespace WebQLCV_DA.Controllers
{
	[Authorize]
	public class ProjectsController : Controller
	{
		private readonly AppDbContext _context;

		public ProjectsController(AppDbContext context)
		{
			_context = context;
		}

		private int GetCurrentUserId()
		{
			var idStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
			return int.TryParse(idStr, out var id) ? id : 0;
		}

		private async Task<(Project? project, WorkspaceMember? wsMember, ProjectRole? effectiveRole)> GetProjectAccessAsync(int projectId, int userId)
		{
			var project = await _context.Projects
				.Include(p => p.Workspace)
				.Include(p => p.Members)
					.ThenInclude(m => m.User)
				.Include(p => p.Columns)
				.FirstOrDefaultAsync(p => p.Id == projectId);

			if (project == null)
				return (null, null, null);

			var wsMember = await _context.WorkspaceMembers
				.FirstOrDefaultAsync(wm => wm.WorkspaceId == project.WorkspaceId && wm.UserId == userId);

			if (wsMember == null)
				return (project, null, null);

			var projMember = project.Members.FirstOrDefault(m => m.UserId == userId);
			if (projMember != null)
				return (project, wsMember, projMember.Role);

			if (project.IsPrivate)
				return (project, wsMember, null);

			var role = wsMember.Role switch
			{
				WorkspaceRole.Owner or WorkspaceRole.Admin => ProjectRole.PM,
				WorkspaceRole.Member => ProjectRole.Member,
				_ => ProjectRole.Viewer
			};
			return (project, wsMember, role);
		}

		// Tạo Dự án mới (hỗ trợ chọn Mẫu dự án đời sống 1 chạm)
		[HttpGet]
		public async Task<IActionResult> Create(int workspaceId)
		{
			var userId = GetCurrentUserId();
			var wsMember = await _context.WorkspaceMembers
				.Include(wm => wm.Workspace)
				.FirstOrDefaultAsync(wm => wm.WorkspaceId == workspaceId && wm.UserId == userId);

			if (wsMember == null || wsMember.Role == WorkspaceRole.Guest)
				return Forbid();

			ViewBag.WorkspaceName = wsMember.Workspace?.Name;
			ViewBag.Templates = ProjectTemplates.All;
			return View(new Project { WorkspaceId = workspaceId });
		}

		[HttpPost]
		[ValidateAntiForgeryToken]
		public async Task<IActionResult> Create(Project model, string? templateKey = "blank", bool includeSampleTasks = true)
		{
			var userId = GetCurrentUserId();
			var wsMember = await _context.WorkspaceMembers
				.FirstOrDefaultAsync(wm => wm.WorkspaceId == model.WorkspaceId && wm.UserId == userId);

			if (wsMember == null || wsMember.Role == WorkspaceRole.Guest)
				return Forbid();

			if (model.StartDate.HasValue && model.EndDate.HasValue && model.EndDate.Value.Date < model.StartDate.Value.Date)
			{
				ModelState.AddModelError(nameof(Project.EndDate), "Ngày kết thúc phải lớn hơn hoặc bằng ngày bắt đầu.");
			}

			if (!ModelState.IsValid)
			{
				var ws = await _context.Workspaces.AsNoTracking().FirstOrDefaultAsync(w => w.Id == model.WorkspaceId);
				ViewBag.WorkspaceName = ws?.Name;
				ViewBag.Templates = ProjectTemplates.All;
				ViewBag.SelectedTemplate = templateKey;
				return View(model);
			}

			var project = new Project
			{
				WorkspaceId = model.WorkspaceId,
				CreatedById = userId,
				Name = model.Name.Trim(),
				Description = model.Description?.Trim(),
				IsPrivate = model.IsPrivate,
				StartDate = model.StartDate,
				EndDate = model.EndDate,
				Status = ProjectStatus.Active
			};

			_context.Projects.Add(project);
			await _context.SaveChangesAsync();

			// Tự động gán người tạo làm PM của dự án
			_context.ProjectMembers.Add(new ProjectMember
			{
				ProjectId = project.Id,
				UserId = userId,
				Role = ProjectRole.PM
			});

			// NOTE: Dựng cột, nhãn và công việc mẫu dựa theo Template đời sống mà người dùng đã chọn
			var template = ProjectTemplates.GetByKey(templateKey);
			var createdColumns = new List<BoardColumn>();
			for (int i = 0; i < template.Columns.Count; i++)
			{
				var (colName, colColor, isCompleted) = template.Columns[i];
				var col = new BoardColumn
				{
					ProjectId = project.Id,
					Name = colName,
					Color = colColor,
					Position = i + 1,
					IsCompletedColumn = isCompleted
				};
				createdColumns.Add(col);
				_context.BoardColumns.Add(col);
			}

			foreach (var (lblName, lblColor) in template.Labels)
			{
				_context.Labels.Add(new Label
				{
					ProjectId = project.Id,
					Name = lblName,
					Color = lblColor
				});
			}

			await _context.SaveChangesAsync();

			if (includeSampleTasks && template.SampleTasks.Count > 0 && createdColumns.Count > 0)
			{
				var todayVn = TaskProjectHelper.TodayVietnam();
				for (int idx = 0; idx < template.SampleTasks.Count; idx++)
				{
					var sample = template.SampleTasks[idx];
					var targetCol = createdColumns[Math.Clamp(sample.ColumnIndex, 0, createdColumns.Count - 1)];

					var sampleTask = new TaskItem
					{
						ProjectId = project.Id,
						ColumnId = targetCol.Id,
						CreatedById = userId,
						AssigneeId = userId,
						Title = sample.Title,
						Priority = TaskPriority.Medium,
						DueDate = todayVn.AddDays(idx + 2),
						EstimatedCost = sample.EstimatedCost,
						Position = idx + 1
					};
					_context.TaskItems.Add(sampleTask);
					await _context.SaveChangesAsync();

					for (int sIdx = 0; sIdx < sample.Subtasks.Count; sIdx++)
					{
						_context.TaskSubtasks.Add(new TaskSubtask
						{
							TaskItemId = sampleTask.Id,
							Title = sample.Subtasks[sIdx],
							Position = sIdx + 1
						});
					}
				}
				await _context.SaveChangesAsync();
			}

			return RedirectToAction(nameof(Board), new { id = project.Id });
		}

		// Giao diện Bảng Kanban (hiển thị các cột)
		public async Task<IActionResult> Board(int id)
		{
			var userId = GetCurrentUserId();
			var (project, _, role) = await GetProjectAccessAsync(id, userId);

			if (project == null) return NotFound();
			if (role == null) return Forbid();

			var tasks = await _context.TaskItems
				.Where(t => t.ProjectId == id && !t.IsArchived)
				.Include(t => t.Assignee)
				.Include(t => t.Subtasks)
				.Include(t => t.Attachments)
				.Include(t => t.Comments)
				.Include(t => t.TaskLabels)
					.ThenInclude(tl => tl.Label)
				.OrderBy(t => t.Position)
				.ToListAsync();

			var labels = await _context.Labels
				.Where(l => l.ProjectId == id)
				.OrderBy(l => l.Name)
				.ToListAsync();

			List<User> boardMembers;
			if (project.IsPrivate)
			{
				boardMembers = project.Members
					.Where(m => m.User != null)
					.Select(m => m.User!)
					.ToList();
			}
			else
			{
				boardMembers = await _context.WorkspaceMembers
					.Where(wm => wm.WorkspaceId == project.WorkspaceId && wm.User != null)
					.Select(wm => wm.User!)
					.ToListAsync();
			}

			boardMembers = boardMembers
				.Concat(tasks.Where(t => t.Assignee != null).Select(t => t.Assignee!))
				.DistinctBy(u => u.Id)
				.OrderBy(u => u.FullName)
				.ToList();

			ViewBag.EffectiveRole = role.Value;
			ViewBag.Tasks = tasks;
			ViewBag.Labels = labels;
			ViewBag.BoardMembers = boardMembers;
			return View(project);
		}

		/// <summary>
		/// Trang Chia sẻ công khai Chỉ-xem (Read-only Public Link) không bắt buộc đăng ký / đăng nhập.
		/// Giúp gửi nhanh lịch trình du lịch, checklist sự kiện hoặc tiến độ cho cả nhóm xem trên điện thoại.
		/// </summary>
		[AllowAnonymous]
		[HttpGet("/Projects/Shared/{token}")]
		public async Task<IActionResult> Shared(string token)
		{
			if (string.IsNullOrWhiteSpace(token))
				return NotFound();

			var project = await _context.Projects
				.AsNoTracking()
				.Include(p => p.Workspace)
				.Include(p => p.Columns)
				.FirstOrDefaultAsync(p => p.PublicShareToken == token.Trim());

			if (project == null)
				return NotFound();

			var tasks = await _context.TaskItems
				.AsNoTracking()
				.Where(t => t.ProjectId == project.Id && !t.IsArchived)
				.Include(t => t.Assignee)
				.Include(t => t.Subtasks)
				.Include(t => t.TaskLabels)
					.ThenInclude(tl => tl.Label)
				.OrderBy(t => t.Position)
				.ToListAsync();

			ViewBag.Tasks = tasks;
			return View(project);
		}

		// Bật / Đổi mới / Tắt link chia sẻ công khai chỉ-xem (Chỉ PM)
		[HttpPost]
		[ValidateAntiForgeryToken]
		public async Task<IActionResult> TogglePublicShare(int projectId, bool enable)
		{
			var userId = GetCurrentUserId();
			var (project, _, role) = await GetProjectAccessAsync(projectId, userId);

			if (project == null) return NotFound();
			if (role != ProjectRole.PM) return Forbid();

			project.PublicShareToken = enable
				? Convert.ToHexString(RandomNumberGenerator.GetBytes(12)).ToLowerInvariant()
				: null;

			await _context.SaveChangesAsync();
			TempData["Success"] = enable
				? "Đã bật liên kết chia sẻ công khai (chế độ Chỉ xem)."
				: "Đã tắt liên kết chia sẻ công khai.";

			return RedirectToAction(nameof(Settings), new { id = projectId });
		}

		// Trang Báo cáo & Biểu đồ tiến độ dự án (Chart.js) + Tổng hợp chi phí
		[HttpGet]
		public async Task<IActionResult> Report(int id)
		{
			var userId = GetCurrentUserId();
			var (project, _, role) = await GetProjectAccessAsync(id, userId);

			if (project == null) return NotFound();
			if (role == null) return Forbid();

			var tasks = await _context.TaskItems
				.Where(t => t.ProjectId == id && !t.IsArchived)
				.Include(t => t.Column)
				.Include(t => t.Assignee)
				.ToListAsync();

			static bool IsDoneCol(BoardColumn? col) => TaskProjectHelper.IsDoneColumn(col);

			var today = TaskProjectHelper.TodayVietnam();
			var orderedCols = project.Columns.OrderBy(c => c.Position).ToList();

			var vm = new ProjectReportViewModel
			{
				ProjectId = project.Id,
				ProjectName = project.Name,
				WorkspaceId = project.WorkspaceId,
				WorkspaceName = project.Workspace?.Name ?? string.Empty,
				Status = project.Status,
				TotalTasks = tasks.Count,
				DoneTasks = tasks.Count(t => IsDoneCol(t.Column)),
				OverdueTasks = tasks.Count(t => !IsDoneCol(t.Column) && t.DueDate.HasValue && t.DueDate.Value.Date < today),
				UnassignedTasks = tasks.Count(t => !t.AssigneeId.HasValue),
				TotalEstimatedCost = tasks.Sum(t => t.EstimatedCost ?? 0m),
				TotalActualCost = tasks.Sum(t => t.ActualCost ?? 0m),
				ColumnLabels = orderedCols.Select(c => c.Name).ToList(),
				ColumnCounts = orderedCols.Select(c => tasks.Count(t => t.ColumnId == c.Id)).ToList(),
				ColumnColors = orderedCols.Select(c => c.Color).ToList()
			};

			foreach (TaskPriority p in Enum.GetValues(typeof(TaskPriority)))
			{
				vm.PriorityLabels.Add(TaskProjectHelper.GetPriorityLabel(p));
				vm.PriorityCounts.Add(tasks.Count(t => t.Priority == p));
			}

			var memberGroups = tasks
				.GroupBy(t => t.Assignee?.FullName ?? "Chưa giao")
				.OrderByDescending(g => g.Count())
				.ToList();

			foreach (var g in memberGroups)
			{
				int doneCount = g.Count(t => IsDoneCol(t.Column));
				vm.MemberLabels.Add(g.Key);
				vm.MemberDoneCounts.Add(doneCount);
				vm.MemberPendingCounts.Add(g.Count() - doneCount);
			}

			return View(vm);
		}

		/// <summary>
		/// Xuất danh sách công việc & chi phí của dự án ra file CSV (mở trực tiếp bằng Microsoft Excel hỗ trợ tiếng Việt UTF-8 BOM).
		/// </summary>
		[HttpGet]
		public async Task<IActionResult> ExportCsv(int id)
		{
			var userId = GetCurrentUserId();
			var (project, _, role) = await GetProjectAccessAsync(id, userId);

			if (project == null) return NotFound();
			if (role == null) return Forbid();

			var tasks = await _context.TaskItems
				.AsNoTracking()
				.Where(t => t.ProjectId == id && !t.IsArchived)
				.Include(t => t.Column)
				.Include(t => t.Assignee)
				.OrderBy(t => t.Column!.Position)
				.ThenBy(t => t.Position)
				.ToListAsync();

			static string CsvEscape(string? val)
			{
				if (string.IsNullOrEmpty(val)) return "\"\"";
				return "\"" + val.Replace("\"", "\"\"") + "\"";
			}

			var sb = new StringBuilder();
			sb.AppendLine("Mã việc,Tiêu đề,Cột trạng thái,Đã xong,Độ ưu tiên,Người thực hiện,Ngày bắt đầu,Hạn chót,Chi phí dự kiến (VNĐ),Chi phí thực tế (VNĐ)");

			foreach (var t in tasks)
			{
				bool done = TaskProjectHelper.IsDoneColumn(t.Column);
				sb.AppendLine(string.Join(",",
					t.Id,
					CsvEscape(t.Title),
					CsvEscape(t.Column?.Name),
					done ? "Có" : "Chưa",
					CsvEscape(TaskProjectHelper.GetPriorityLabel(t.Priority)),
					CsvEscape(t.Assignee?.FullName ?? "Chưa giao"),
					t.StartDate?.ToString("dd/MM/yyyy") ?? "",
					t.DueDate?.ToString("dd/MM/yyyy") ?? "",
					t.EstimatedCost?.ToString("0") ?? "0",
					t.ActualCost?.ToString("0") ?? "0"
				));
			}

			var utf8Bom = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
			var fileName = $"BaoCao_DuAn_{project.Id}_{TaskProjectHelper.TodayVietnam():yyyyMMdd}.csv";
			return File(utf8Bom, "text/csv; charset=utf-8", fileName);
		}

		// Trang Lịch Deadline của riêng 1 Dự án (/Projects/Calendar/{id})
		[HttpGet]
		public async Task<IActionResult> Calendar(int id)
		{
			var userId = GetCurrentUserId();
			var (project, _, role) = await GetProjectAccessAsync(id, userId);

			if (project == null) return NotFound();
			if (role == null) return Forbid();

			var today = TaskProjectHelper.TodayVietnam();
			bool canEdit = role != ProjectRole.Viewer;

			var tasks = await _context.TaskItems
				.Where(t => t.ProjectId == id && !t.IsArchived)
				.Include(t => t.Column)
				.Include(t => t.Assignee)
				.Include(t => t.Subtasks)
				.ToListAsync();

			var vm = new CalendarViewModel
			{
				Mode = "project",
				PageTitle = $"Lịch Deadline - {project.Name}",
				Subtitle = "Kéo-thả công việc sang ngày khác hoặc bấm vào thẻ để cập nhật nhanh hạn chót",
				ProjectId = project.Id,
				ProjectName = project.Name,
				WorkspaceId = project.WorkspaceId,
				WorkspaceName = project.Workspace?.Name ?? string.Empty,
				CanEditBoard = canEdit
			};

			var assigneeOpts = tasks
				.Where(t => t.Assignee != null)
				.Select(t => t.Assignee!)
				.DistinctBy(u => u.Id)
				.OrderBy(u => u.FullName)
				.Select(u => new CalendarFilterOption { Value = u.Id.ToString(), Label = u.FullName })
				.ToList();

			if (tasks.Any(t => !t.AssigneeId.HasValue))
			{
				assigneeOpts.Insert(0, new CalendarFilterOption { Value = "unassigned", Label = "Chưa giao việc" });
			}
			vm.AssigneeFilters = assigneeOpts;

			foreach (var t in tasks)
			{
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
						ProjectId = project.Id,
						ProjectName = project.Name,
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

		// Trang Cài đặt & Quản lý thành viên dự án
		public async Task<IActionResult> Settings(int id)
		{
			var userId = GetCurrentUserId();
			var (project, _, role) = await GetProjectAccessAsync(id, userId);

			if (project == null) return NotFound();
			if (role == null) return Forbid();

			var existingIds = project.Members.Select(m => m.UserId).ToHashSet();
			var availableWsMembers = await _context.WorkspaceMembers
				.Where(wm => wm.WorkspaceId == project.WorkspaceId && !existingIds.Contains(wm.UserId))
				.Include(wm => wm.User)
				.ToListAsync();

			ViewBag.EffectiveRole = role.Value;
			ViewBag.CurrentUserId = userId;
			ViewBag.AvailableMembers = availableWsMembers;
			return View(project);
		}

		// Cập nhật thông tin dự án (Chỉ PM)
		[HttpPost]
		[ValidateAntiForgeryToken]
		public async Task<IActionResult> Update(Project model)
		{
			var userId = GetCurrentUserId();
			var (project, _, role) = await GetProjectAccessAsync(model.Id, userId);

			if (project == null) return NotFound();
			if (role != ProjectRole.PM) return Forbid();

			if (string.IsNullOrWhiteSpace(model.Name))
			{
				TempData["Error"] = "Tên dự án không được để trống.";
				return RedirectToAction(nameof(Settings), new { id = project.Id });
			}

			if (model.StartDate.HasValue && model.EndDate.HasValue && model.EndDate.Value.Date < model.StartDate.Value.Date)
			{
				TempData["Error"] = "Ngày kết thúc phải lớn hơn hoặc bằng ngày bắt đầu.";
				return RedirectToAction(nameof(Settings), new { id = project.Id });
			}

			project.Name = model.Name.Trim();
			project.Description = model.Description?.Trim();
			project.Status = model.Status;
			project.IsPrivate = model.IsPrivate;
			project.StartDate = model.StartDate;
			project.EndDate = model.EndDate;
			await _context.SaveChangesAsync();

			TempData["Success"] = "Đã cập nhật thông tin dự án.";
			return RedirectToAction(nameof(Settings), new { id = project.Id });
		}

		// Xóa dự án (Chỉ PM)
		[HttpPost]
		[ValidateAntiForgeryToken]
		public async Task<IActionResult> Delete(int id)
		{
			var userId = GetCurrentUserId();
			var (project, _, role) = await GetProjectAccessAsync(id, userId);

			if (project == null) return NotFound();
			if (role != ProjectRole.PM) return Forbid();

			int wsId = project.WorkspaceId;
			_context.Projects.Remove(project);
			await _context.SaveChangesAsync();

			TempData["Success"] = "Đã xóa dự án.";
			return RedirectToAction("Details", "Workspaces", new { id = wsId });
		}

		// Thêm thành viên từ Workspace vào Dự án (Chỉ PM)
		[HttpPost]
		[ValidateAntiForgeryToken]
		public async Task<IActionResult> AddMember(int projectId, int targetUserId, ProjectRole role)
		{
			var userId = GetCurrentUserId();
			var (project, _, myRole) = await GetProjectAccessAsync(projectId, userId);

			if (project == null) return NotFound();
			if (myRole != ProjectRole.PM) return Forbid();

			bool inWorkspace = await _context.WorkspaceMembers
				.AnyAsync(wm => wm.WorkspaceId == project.WorkspaceId && wm.UserId == targetUserId);
			if (!inWorkspace)
			{
				TempData["Error"] = "Người dùng không thuộc Workspace này.";
				return RedirectToAction(nameof(Settings), new { id = projectId });
			}

			bool alreadyInProject = project.Members.Any(m => m.UserId == targetUserId);
			if (!alreadyInProject)
			{
				_context.ProjectMembers.Add(new ProjectMember
				{
					ProjectId = projectId,
					UserId = targetUserId,
					Role = role
				});
				await _context.SaveChangesAsync();
				TempData["Success"] = "Đã thêm thành viên vào dự án.";
			}

			return RedirectToAction(nameof(Settings), new { id = projectId });
		}

		// Đổi vai trò thành viên dự án (Chỉ PM)
		[HttpPost]
		[ValidateAntiForgeryToken]
		public async Task<IActionResult> ChangeMemberRole(int projectId, int memberId, ProjectRole role)
		{
			var userId = GetCurrentUserId();
			var (project, _, myRole) = await GetProjectAccessAsync(projectId, userId);

			if (project == null) return NotFound();
			if (myRole != ProjectRole.PM) return Forbid();

			var member = project.Members.FirstOrDefault(m => m.Id == memberId);
			if (member == null) return NotFound();

			if (member.UserId == userId)
			{
				TempData["Error"] = "Bạn không thể tự thay đổi vai trò của chính mình.";
				return RedirectToAction(nameof(Settings), new { id = projectId });
			}

			if (member.Role == ProjectRole.PM && role != ProjectRole.PM &&
				project.Members.Count(m => m.Role == ProjectRole.PM) <= 1)
			{
				TempData["Error"] = "Dự án phải có ít nhất 1 PM.";
				return RedirectToAction(nameof(Settings), new { id = projectId });
			}

			member.Role = role;
			await _context.SaveChangesAsync();
			TempData["Success"] = "Đã đổi vai trò thành viên.";
			return RedirectToAction(nameof(Settings), new { id = projectId });
		}

		// Xóa thành viên khỏi dự án (Chỉ PM)
		[HttpPost]
		[ValidateAntiForgeryToken]
		public async Task<IActionResult> RemoveMember(int projectId, int memberId)
		{
			var userId = GetCurrentUserId();
			var (project, _, myRole) = await GetProjectAccessAsync(projectId, userId);

			if (project == null) return NotFound();
			if (myRole != ProjectRole.PM) return Forbid();

			var member = project.Members.FirstOrDefault(m => m.Id == memberId);
			if (member == null) return NotFound();

			if (member.UserId == userId)
			{
				TempData["Error"] = "Bạn không thể tự xóa chính mình khỏi dự án.";
				return RedirectToAction(nameof(Settings), new { id = projectId });
			}

			if (member.Role == ProjectRole.PM && project.Members.Count(m => m.Role == ProjectRole.PM) <= 1)
			{
				TempData["Error"] = "Không thể xóa PM cuối cùng của dự án.";
				return RedirectToAction(nameof(Settings), new { id = projectId });
			}

			_context.ProjectMembers.Remove(member);
			await _context.SaveChangesAsync();
			TempData["Success"] = "Đã xóa thành viên khỏi dự án.";
			return RedirectToAction(nameof(Settings), new { id = projectId });
		}

		// --- QUẢN LÝ CỘT TRẠNG THÁI (BOARD COLUMNS - CÓ CỜ IsCompletedColumn) ---

		[HttpPost]
		[ValidateAntiForgeryToken]
		public async Task<IActionResult> AddColumn(int projectId, string name, string color, bool isCompletedColumn = false)
		{
			var userId = GetCurrentUserId();
			var (project, _, myRole) = await GetProjectAccessAsync(projectId, userId);

			if (project == null) return NotFound();
			if (myRole != ProjectRole.PM) return Forbid();

			if (string.IsNullOrWhiteSpace(name))
			{
				TempData["Error"] = "Tên cột không được để trống.";
				return RedirectToAction(nameof(Board), new { id = projectId });
			}

			int nextPos = project.Columns.Any() ? project.Columns.Max(c => c.Position) + 1 : 1;
			_context.BoardColumns.Add(new BoardColumn
			{
				ProjectId = projectId,
				Name = name.Trim(),
				Color = string.IsNullOrWhiteSpace(color) ? "#6c757d" : color,
				Position = nextPos,
				IsCompletedColumn = isCompletedColumn || TaskProjectHelper.IsDoneColumn(name)
			});
			await _context.SaveChangesAsync();

			return RedirectToAction(nameof(Board), new { id = projectId });
		}

		[HttpPost]
		[ValidateAntiForgeryToken]
		public async Task<IActionResult> RenameColumn(int projectId, int columnId, string name, string color, bool isCompletedColumn = false)
		{
			var userId = GetCurrentUserId();
			var (project, _, myRole) = await GetProjectAccessAsync(projectId, userId);

			if (project == null) return NotFound();
			if (myRole != ProjectRole.PM) return Forbid();

			var col = project.Columns.FirstOrDefault(c => c.Id == columnId);
			if (col == null) return NotFound();

			if (!string.IsNullOrWhiteSpace(name))
			{
				col.Name = name.Trim();
				if (!string.IsNullOrWhiteSpace(color)) col.Color = color;
				col.IsCompletedColumn = isCompletedColumn;
				await _context.SaveChangesAsync();
			}

			return RedirectToAction(nameof(Board), new { id = projectId });
		}

		[HttpPost]
		[ValidateAntiForgeryToken]
		public async Task<IActionResult> MoveColumn(int projectId, int columnId, string direction)
		{
			var userId = GetCurrentUserId();
			var (project, _, myRole) = await GetProjectAccessAsync(projectId, userId);

			if (project == null) return NotFound();
			if (myRole != ProjectRole.PM) return Forbid();

			var cols = project.Columns.OrderBy(c => c.Position).ToList();
			int idx = cols.FindIndex(c => c.Id == columnId);
			if (idx == -1) return NotFound();

			int targetIdx = direction == "left" ? idx - 1 : idx + 1;
			if (targetIdx >= 0 && targetIdx < cols.Count)
			{
				(cols[idx], cols[targetIdx]) = (cols[targetIdx], cols[idx]);
				for (int i = 0; i < cols.Count; i++)
					cols[i].Position = i + 1;

				await _context.SaveChangesAsync();
			}

			return RedirectToAction(nameof(Board), new { id = projectId });
		}

		[HttpPost]
		[ValidateAntiForgeryToken]
		public async Task<IActionResult> DeleteColumn(int projectId, int columnId)
		{
			var userId = GetCurrentUserId();
			var (project, _, myRole) = await GetProjectAccessAsync(projectId, userId);

			if (project == null) return NotFound();
			if (myRole != ProjectRole.PM) return Forbid();

			if (project.Columns.Count <= 1)
			{
				TempData["Error"] = "Dự án phải giữ lại ít nhất 1 cột trạng thái.";
				return RedirectToAction(nameof(Board), new { id = projectId });
			}

			bool hasTasks = await _context.TaskItems.AnyAsync(t => t.ColumnId == columnId && !t.IsArchived);
			if (hasTasks)
			{
				TempData["Error"] = "Cột này đang có công việc. Hãy kéo hết công việc sang cột khác trước khi xóa.";
				return RedirectToAction(nameof(Board), new { id = projectId });
			}

			var col = project.Columns.FirstOrDefault(c => c.Id == columnId);
			if (col != null)
			{
				_context.BoardColumns.Remove(col);
				await _context.SaveChangesAsync();
			}

			return RedirectToAction(nameof(Board), new { id = projectId });
		}
	}
}
