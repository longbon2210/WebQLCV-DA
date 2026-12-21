namespace WebQLCV_DA.Models
{
	/// <summary>
	/// ViewModel dùng chung cho cả Lịch Deadline theo Dự án (/Projects/Calendar/{id})
	/// và Lịch Deadline cá nhân (/Tasks/Calendar).
	/// </summary>
	public class CalendarViewModel
	{
		// "project" hoặc "personal" để tái sử dụng chung 1 trang Razor Calendar.cshtml
		public string Mode { get; set; } = "personal";
		public string PageTitle { get; set; } = "Lịch Deadline";
		public string Subtitle { get; set; } = string.Empty;

		public int? ProjectId { get; set; }
		public string? ProjectName { get; set; }
		public int? WorkspaceId { get; set; }
		public string? WorkspaceName { get; set; }
		public bool CanEditBoard { get; set; }

		// Danh sách sự kiện đã gắn ngày (StartDate hoặc DueDate) truyền sang FullCalendar
		public List<CalendarEventDto> Events { get; set; } = new();

		// Danh sách việc chưa đặt ngày hạn để người dùng bấm gắn ngày nhanh trực tiếp từ trang Lịch
		public List<UnscheduledTaskDto> UnscheduledTasks { get; set; } = new();

		// Danh sách bộ lọc phụ (theo Thành viên nếu đang ở Dự án, hoặc theo Dự án nếu ở Lịch cá nhân)
		public List<CalendarFilterOption> ProjectFilters { get; set; } = new();
		public List<CalendarFilterOption> AssigneeFilters { get; set; } = new();
	}

	public class CalendarFilterOption
	{
		public string Value { get; set; } = string.Empty;
		public string Label { get; set; } = string.Empty;
	}

	public class CalendarEventDto
	{
		public int Id { get; set; }
		public string Title { get; set; } = string.Empty;
		public string RawTitle { get; set; } = string.Empty;
		public string Start { get; set; } = string.Empty;
		public string? End { get; set; }
		public string Color { get; set; } = "#2563eb";
		public bool Editable { get; set; }

		public int ProjectId { get; set; }
		public string ProjectName { get; set; } = string.Empty;
		public string ColumnName { get; set; } = string.Empty;
		public string ColumnColor { get; set; } = "#6c757d";
		public string Priority { get; set; } = string.Empty;
		public string PriorityLabel { get; set; } = string.Empty;
		public string StatusLabel { get; set; } = string.Empty;
		public int? AssigneeId { get; set; }
		public string AssigneeName { get; set; } = string.Empty;
		public string Description { get; set; } = string.Empty;
		public string? StartDateText { get; set; }
		public string? DueDateText { get; set; }
		public bool HadStartDate { get; set; }
		public bool HadDueDate { get; set; }
		public bool IsDone { get; set; }
		public int SubtaskDone { get; set; }
		public int SubtaskTotal { get; set; }
	}

	public class UnscheduledTaskDto
	{
		public int Id { get; set; }
		public string Title { get; set; } = string.Empty;
		public int ProjectId { get; set; }
		public string ProjectName { get; set; } = string.Empty;
		public string ColumnName { get; set; } = string.Empty;
		public TaskPriority Priority { get; set; }
		public int? AssigneeId { get; set; }
		public string AssigneeName { get; set; } = string.Empty;
		public bool CanEdit { get; set; }
	}
}
