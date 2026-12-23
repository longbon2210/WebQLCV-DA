namespace WebQLCV_DA.Models
{
	public class ProjectReportViewModel
	{
		public int ProjectId { get; set; }
		public string ProjectName { get; set; } = string.Empty;
		public int WorkspaceId { get; set; }
		public string WorkspaceName { get; set; } = string.Empty;
		public ProjectStatus Status { get; set; }

		public int TotalTasks { get; set; }
		public int DoneTasks { get; set; }
		public int OverdueTasks { get; set; }
		public int UnassignedTasks { get; set; }
		public int CompletionPercent => TotalTasks == 0 ? 0 : (DoneTasks * 100 / TotalTasks);

		public decimal TotalEstimatedCost { get; set; }
		public decimal TotalActualCost { get; set; }
		public bool HasAnyCost => TotalEstimatedCost > 0 || TotalActualCost > 0;

		public List<string> ColumnLabels { get; set; } = new();
		public List<int> ColumnCounts { get; set; } = new();
		public List<string> ColumnColors { get; set; } = new();

		public List<string> PriorityLabels { get; set; } = new();
		public List<int> PriorityCounts { get; set; } = new();

		public List<string> MemberLabels { get; set; } = new();
		public List<int> MemberDoneCounts { get; set; } = new();
		public List<int> MemberPendingCounts { get; set; } = new();
	}
}
