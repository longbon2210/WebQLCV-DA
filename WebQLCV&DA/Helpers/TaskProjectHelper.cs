using WebQLCV_DA.Models;

namespace WebQLCV_DA.Helpers
{
	/// <summary>
	/// Tập hợp các hàm dùng chung giữa Dashboard, Lịch Deadline, Kanban, Thông báo và Báo cáo:
	/// - Chuẩn hóa múi giờ Việt Nam (GMT+7) tránh lệch ngày với Server hosting ở Mỹ/Châu Âu (Somee).
	/// - Xác định cột Hoàn thành theo cờ IsCompletedColumn hoặc quy ước tên.
	/// - Việt hóa toàn bộ nhãn Enum (Độ ưu tiên, Trạng thái dự án, Vai trò, Chu kỳ lặp).
	/// </summary>
	public static class TaskProjectHelper
	{
		private static readonly TimeZoneInfo VietnamTimeZone = ResolveVietnamTimeZone();

		private static TimeZoneInfo ResolveVietnamTimeZone()
		{
			// Windows dùng "SE Asia Standard Time", Linux/Docker dùng "Asia/Ho_Chi_Minh"
			foreach (var id in new[] { "SE Asia Standard Time", "Asia/Ho_Chi_Minh", "Asia/Bangkok" })
			{
				try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
				catch { /* Thử ID tiếp theo */ }
			}
			return TimeZoneInfo.CreateCustomTimeZone("VN_UTC7", TimeSpan.FromHours(7), "Giờ Việt Nam", "ICT");
		}

		/// <summary>
		/// Lấy thời gian hiện tại chuẩn theo múi giờ Việt Nam (GMT+7), bất kể máy chủ đặt ở đâu.
		/// </summary>
		public static DateTime NowVietnam()
			=> TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, VietnamTimeZone);

		/// <summary>
		/// Lấy ngày hôm nay (00:00:00) theo múi giờ Việt Nam (GMT+7) để tính Quá hạn / Hôm nay chính xác 100%.
		/// </summary>
		public static DateTime TodayVietnam() => NowVietnam().Date;

		/// <summary>
		/// Đổi mốc thời gian UTC lưu trong Database sang giờ Việt Nam (GMT+7) để hiển thị cho người dùng.
		/// </summary>
		public static DateTime ToVietnamTime(DateTime utcOrUnspecified)
		{
			var utc = utcOrUnspecified.Kind == DateTimeKind.Local
				? utcOrUnspecified.ToUniversalTime()
				: DateTime.SpecifyKind(utcOrUnspecified, DateTimeKind.Utc);
			return TimeZoneInfo.ConvertTimeFromUtc(utc, VietnamTimeZone);
		}

		/// <summary>
		/// Kiểm tra một cột Kanban có được tính là "Đã hoàn thành" hay không.
		/// NOTE: Ưu tiên cờ IsCompletedColumn do người dùng tick (VD cột "Paid", "Đã giao"),
		/// đồng thời tương thích ngược với các cột cũ đặt tên "Done", "Hoàn thành", "Completed".
		/// </summary>
		public static bool IsDoneColumn(BoardColumn? column)
		{
			if (column == null) return false;
			if (column.IsCompletedColumn) return true;
			return IsDoneColumn(column.Name);
		}

		public static bool IsDoneColumn(string? columnName)
		{
			if (string.IsNullOrWhiteSpace(columnName)) return false;
			var normalized = columnName.Trim().ToLowerInvariant();
			return normalized == "done" || normalized == "hoàn thành" || normalized == "completed";
		}

		// --- VIỆT HÓA NHÃN HIỂN THỊ TOÀN HỆ THỐNG ---

		public static string GetPriorityLabel(TaskPriority priority) => priority switch
		{
			TaskPriority.Urgent => "Khẩn cấp",
			TaskPriority.High => "Cao",
			TaskPriority.Medium => "Trung bình",
			_ => "Thấp"
		};

		public static string GetProjectStatusLabel(ProjectStatus status) => status switch
		{
			ProjectStatus.Active => "Đang hoạt động",
			ProjectStatus.OnHold => "Tạm dừng",
			ProjectStatus.Completed => "Đã hoàn thành",
			ProjectStatus.Archived => "Lưu trữ",
			_ => status.ToString()
		};

		public static string GetRecurrenceLabel(RecurrenceRule rule) => rule switch
		{
			RecurrenceRule.Daily => "Hàng ngày",
			RecurrenceRule.Weekly => "Hàng tuần",
			RecurrenceRule.Monthly => "Hàng tháng",
			_ => "Không lặp"
		};

		public static string GetWorkspaceRoleLabel(WorkspaceRole role) => role switch
		{
			WorkspaceRole.Owner => "Chủ nhóm",
			WorkspaceRole.Admin => "Quản trị",
			WorkspaceRole.Member => "Thành viên",
			WorkspaceRole.Guest => "Khách xem",
			_ => role.ToString()
		};

		public static string GetProjectRoleLabel(ProjectRole role) => role switch
		{
			ProjectRole.PM => "Quản lý (PM)",
			ProjectRole.Member => "Thành viên",
			ProjectRole.Viewer => "Chỉ xem",
			_ => role.ToString()
		};

		public static string FormatVnd(decimal? amount)
		{
			if (!amount.HasValue) return "—";
			return string.Format(System.Globalization.CultureInfo.GetCultureInfo("vi-VN"), "{0:N0} ₫", amount.Value);
		}

		/// <summary>
		/// Tính ngày hạn tiếp theo khi một công việc định kỳ (Recurring Task) vừa hoàn thành.
		/// </summary>
		public static DateTime CalculateNextRecurringDate(DateTime? previousDate, RecurrenceRule rule, DateTime fallbackToday)
		{
			var baseDate = (previousDate ?? fallbackToday).Date;
			return rule switch
			{
				RecurrenceRule.Daily => baseDate.AddDays(1),
				RecurrenceRule.Weekly => baseDate.AddDays(7),
				RecurrenceRule.Monthly => baseDate.AddMonths(1),
				_ => baseDate
			};
		}

		/// <summary>
		/// Xác định vai trò hiệu lực của người dùng trên 1 dự án
		/// (lưu ý project cần được Include sẵn Members và Workspace.Members).
		/// Trả về null nếu người dùng không có quyền xem dự án này.
		/// </summary>
		public static ProjectRole? GetEffectiveRole(Project? project, int userId)
		{
			if (project?.Workspace == null) return null;

			var wsMember = project.Workspace.Members.FirstOrDefault(m => m.UserId == userId);
			if (wsMember == null) return null;

			var projMember = project.Members.FirstOrDefault(m => m.UserId == userId);
			if (projMember != null) return projMember.Role;

			if (project.IsPrivate) return null;

			return wsMember.Role switch
			{
				WorkspaceRole.Owner or WorkspaceRole.Admin => ProjectRole.PM,
				WorkspaceRole.Member => ProjectRole.Member,
				_ => ProjectRole.Viewer
			};
		}

		/// <summary>
		/// Kiểm tra người dùng có quyền chỉnh sửa công việc trong dự án (không phải Viewer/Guest).
		/// </summary>
		public static bool CanEditProject(Project? project, int userId)
		{
			var role = GetEffectiveRole(project, userId);
			return role.HasValue && role.Value != ProjectRole.Viewer;
		}

		/// <summary>
		/// Chọn màu hiển thị trên Lịch Deadline theo trạng thái hoàn thành, quá hạn hoặc độ ưu tiên.
		/// </summary>
		public static (string Color, string StatusLabel) ResolveCalendarColor(TaskItem task, DateTime today)
		{
			bool isDone = IsDoneColumn(task.Column);
			if (isDone) return ("#198754", "Đã hoàn thành");

			bool isOverdue = task.DueDate.HasValue && task.DueDate.Value.Date < today;
			if (isOverdue) return ("#dc2626", "Quá hạn");

			return task.Priority switch
			{
				TaskPriority.Urgent => ("#ea580c", "Khẩn cấp"),
				TaskPriority.High => ("#d97706", "Ưu tiên cao"),
				TaskPriority.Medium => ("#2563eb", "Trung bình"),
				_ => ("#64748b", "Thấp")
			};
		}

		/// <summary>
		/// Chuyển 1 TaskItem (đã có StartDate hoặc DueDate) thành dữ liệu Event chuẩn cho FullCalendar.
		/// </summary>
		public static CalendarEventDto BuildCalendarEvent(TaskItem task, DateTime today, bool canEdit)
		{
			var (color, statusLabel) = ResolveCalendarColor(task, today);
			bool hasStart = task.StartDate.HasValue;
			bool hasDue = task.DueDate.HasValue;

			// FullCalendar allDay event dùng ngày kết thúc độc quyền (exclusive):
			// ví dụ task kết thúc hết ngày 05/12 thì phải truyền end = "2026-12-06".
			DateTime startDate = hasStart ? task.StartDate!.Value.Date : task.DueDate!.Value.Date;
			string? endExclusiveStr = null;

			if (hasStart && hasDue && task.DueDate!.Value.Date > startDate)
			{
				endExclusiveStr = task.DueDate.Value.Date.AddDays(1).ToString("yyyy-MM-dd");
			}

			int subTotal = task.Subtasks?.Count ?? 0;
			int subDone = task.Subtasks?.Count(s => s.IsDone) ?? 0;
			bool isDone = IsDoneColumn(task.Column);

			return new CalendarEventDto
			{
				Id = task.Id,
				Title = isDone ? $"✓ {task.Title}" : task.Title,
				RawTitle = task.Title,
				Start = startDate.ToString("yyyy-MM-dd"),
				End = endExclusiveStr,
				Color = color,
				Editable = canEdit,
				ProjectId = task.ProjectId,
				ProjectName = task.Project?.Name ?? string.Empty,
				ColumnName = task.Column?.Name ?? string.Empty,
				ColumnColor = task.Column?.Color ?? "#6c757d",
				Priority = task.Priority.ToString(),
				PriorityLabel = GetPriorityLabel(task.Priority),
				StatusLabel = statusLabel,
				AssigneeId = task.AssigneeId,
				AssigneeName = task.Assignee?.FullName ?? "Chưa giao",
				Description = task.Description ?? string.Empty,
				StartDateText = task.StartDate?.ToString("yyyy-MM-dd"),
				DueDateText = task.DueDate?.ToString("yyyy-MM-dd"),
				HadStartDate = hasStart,
				HadDueDate = hasDue,
				IsDone = isDone,
				SubtaskDone = subDone,
				SubtaskTotal = subTotal
			};
		}
		/// <summary>
		/// Tự kiểm tra nhanh (Self-Check) tính đúng đắn của các thuật toán cốt lõi khi chạy ở môi trường Development.
		/// </summary>
		public static void RunDevelopmentSelfChecks()
		{
			// 1. Cột tùy chỉnh (VD: "Paid") có cờ IsCompletedColumn = true phải được tính là Đã hoàn thành
			var customPaidCol = new BoardColumn { Name = "Paid", IsCompletedColumn = true };
			var customOpenCol = new BoardColumn { Name = "Customers List", IsCompletedColumn = false };
			var legacyDoneCol = new BoardColumn { Name = "Hoàn thành", IsCompletedColumn = false };

			System.Diagnostics.Debug.Assert(IsDoneColumn(customPaidCol), "Cột Paid có IsCompletedColumn=true phải là Done");
			System.Diagnostics.Debug.Assert(!IsDoneColumn(customOpenCol), "Cột Customers List không được tính là Done");
			System.Diagnostics.Debug.Assert(IsDoneColumn(legacyDoneCol), "Cột Hoàn thành truyền thống phải là Done");

			// 2. Tính ngày lặp lại (Recurring Task) chính xác cho Ngày / Tuần / Tháng
			var baseDay = new DateTime(2026, 12, 5);
			System.Diagnostics.Debug.Assert(CalculateNextRecurringDate(baseDay, RecurrenceRule.Daily, baseDay) == new DateTime(2026, 12, 6));
			System.Diagnostics.Debug.Assert(CalculateNextRecurringDate(baseDay, RecurrenceRule.Weekly, baseDay) == new DateTime(2026, 12, 12));
			System.Diagnostics.Debug.Assert(CalculateNextRecurringDate(baseDay, RecurrenceRule.Monthly, baseDay) == new DateTime(2027, 1, 5));

			// 3. Múi giờ Việt Nam luôn lệch +7 tiếng so với UTC
			var sampleUtc = new DateTime(2026, 12, 8, 20, 0, 0, DateTimeKind.Utc); // 20:00 UTC ngày 08/12 -> 03:00 sáng ngày 09/12 tại VN
			var vnConverted = ToVietnamTime(sampleUtc);
			System.Diagnostics.Debug.Assert(vnConverted.Date == new DateTime(2026, 12, 9), "Chuyển đổi múi giờ GMT+7 phải sang ngày 09/12");
		}
	}
}
