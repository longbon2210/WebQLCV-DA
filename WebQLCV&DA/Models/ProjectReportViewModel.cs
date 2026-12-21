namespace WebQLCV_DA.Models
{
	/// <summary>
	/// Dữ liệu tổng hợp dùng để vẽ các biểu đồ và KPI trên trang Báo cáo tiến độ Dự án.
	/// </summary>
	public class ProjectReportViewModel
	{
		public int ProjectId { get; set; }
		public string ProjectName { get; set; } = string.Empty;
		public int WorkspaceId { get; set; }
		public string WorkspaceName { get; set; } = string.Empty;
		public ProjectStatus Status { get; set; }

		// Các chỉ số KPI tổng quan
		public int TotalTasks { get; set; }
		public int DoneTasks { get; set; }
		public int OverdueTasks { get; set; }
		public int UnassignedTasks { get; set; }
		public int CompletionPercent => TotalTasks == 0 ? 0 : (DoneTasks * 100 / TotalTasks);

		// NOTE: Tổng hợp ngân sách dự kiến vs chi phí thực tế của cả dự án (dùng cho Du lịch, Đơn hàng, Sự kiện)
		public decimal TotalEstimatedCost { get; set; }
		public decimal TotalActualCost { get; set; }
		public bool HasAnyCost => TotalEstimatedCost > 0 || TotalActualCost > 0;

		// Dữ liệu biểu đồ 1: Số công việc theo từng cột trạng thái
		public List<string> ColumnLabels { get; set; } = new();
		public List<int> ColumnCounts { get; set; } = new();
		public List<string> ColumnColors { get; set; } = new();

		// Dữ liệu biểu đồ 2: Số công việc theo độ ưu tiên
		public List<string> PriorityLabels { get; set; } = new();
		public List<int> PriorityCounts { get; set; } = new();

		// Dữ liệu biểu đồ 3: Khối lượng việc của từng thành viên (Đã xong vs Đang làm)
		public List<string> MemberLabels { get; set; } = new();
		public List<int> MemberDoneCounts { get; set; } = new();
		public List<int> MemberPendingCounts { get; set; } = new();
	}
}
