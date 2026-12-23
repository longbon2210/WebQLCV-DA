namespace WebQLCV_DA.Models
{
	public class DashboardViewModel
	{
		public string UserFullName { get; set; } = string.Empty;

		public int MyPendingTasks { get; set; }
		public int MyOverdueTasks { get; set; }
		public int MyTodayTasks { get; set; }
		public int MyDoneTasks { get; set; }
		public int AccessibleProjectsCount { get; set; }

		public List<string> WorkStatusLabels { get; set; } = new();
		public List<int> WorkStatusCounts { get; set; } = new();
		public List<string> WorkStatusColors { get; set; } = new();

		public List<DashboardProjectSummary> Projects { get; set; } = new();

		public List<DashboardTaskSummary> PriorityTasks { get; set; } = new();
	}

	public class DashboardProjectSummary
	{
		public int ProjectId { get; set; }
		public string ProjectName { get; set; } = string.Empty;
		public string WorkspaceName { get; set; } = string.Empty;
		public ProjectStatus Status { get; set; }
		public int TotalTasks { get; set; }
		public int DoneTasks { get; set; }
		public int OverdueTasks { get; set; }
		public int CompletionPercent => TotalTasks == 0 ? 0 : (DoneTasks * 100 / TotalTasks);
	}

	public class DashboardTaskSummary
	{
		public int TaskId { get; set; }
		public string Title { get; set; } = string.Empty;
		public string ProjectName { get; set; } = string.Empty;
		public string ColumnName { get; set; } = string.Empty;
		public string ColumnColor { get; set; } = "#6c757d";
		public TaskPriority Priority { get; set; }
		public DateTime? DueDate { get; set; }
		public bool IsOverdue { get; set; }
		public bool IsToday { get; set; }
		public int SubtaskDone { get; set; }
		public int SubtaskTotal { get; set; }
	}
}
