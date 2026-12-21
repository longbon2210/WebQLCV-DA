using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace WebQLCV_DA.Models
{
	public enum TaskPriority
	{
		[Display(Name = "Thấp")]
		Low = 1,

		[Display(Name = "Trung bình")]
		Medium = 2,

		[Display(Name = "Cao")]
		High = 3,

		[Display(Name = "Khẩn cấp")]
		Urgent = 4
	}

	/// <summary>
	/// Chu kỳ lặp lại tự động cho các công việc định kỳ trong đời sống
	/// (VD: trả tiền điện hàng tháng, nhập hoa mỗi tuần, báo cáo cuối ngày).
	/// </summary>
	public enum RecurrenceRule
	{
		[Display(Name = "Không lặp lại")]
		None = 0,

		[Display(Name = "Hàng ngày")]
		Daily = 1,

		[Display(Name = "Hàng tuần")]
		Weekly = 2,

		[Display(Name = "Hàng tháng")]
		Monthly = 3
	}

	public class TaskItem
	{
		[Key]
		public int Id { get; set; }

		public int ProjectId { get; set; }
		public Project? Project { get; set; }

		public int ColumnId { get; set; }
		public BoardColumn? Column { get; set; }

		public int CreatedById { get; set; }
		public User? CreatedBy { get; set; }

		public int? AssigneeId { get; set; }
		public User? Assignee { get; set; }

		[Required(ErrorMessage = "Vui lòng nhập tiêu đề công việc")]
		[MaxLength(200, ErrorMessage = "Tiêu đề tối đa 200 ký tự")]
		public string Title { get; set; } = string.Empty;

		public string? Description { get; set; }

		public TaskPriority Priority { get; set; } = TaskPriority.Medium;

		[DataType(DataType.Date)]
		public DateTime? StartDate { get; set; }

		[DataType(DataType.Date)]
		public DateTime? DueDate { get; set; }

		// --- TÍNH NĂNG ĐỜI SỐNG 1: CÔNG VIỆC LẶP LẠI (RECURRING TASK) ---
		public RecurrenceRule Recurrence { get; set; } = RecurrenceRule.None;

		// Tránh nhân bản trùng lặp nhiều lần nếu người dùng kéo qua kéo lại cột Done
		public bool RecurrenceGenerated { get; set; } = false;

		// --- TÍNH NĂNG ĐỜI SỐNG 2: CHI PHÍ / NGÂN SÁCH TRÊN MỖI ĐẦU VIỆC (VNĐ) ---
		// Phục vụ quản lý đơn hàng shop nhỏ, chi tiêu chuyến du lịch hoặc ngân sách sự kiện
		[Column(TypeName = "decimal(18,2)")]
		public decimal? EstimatedCost { get; set; }

		[Column(TypeName = "decimal(18,2)")]
		public decimal? ActualCost { get; set; }

		// Lưu ngày đã gửi nhắc sắp đến hạn để Background Service không bắn thông báo lặp lại
		public DateTime? LastDeadlineReminderUtc { get; set; }

		public int Position { get; set; }

		public bool IsArchived { get; set; } = false;

		public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
		public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

		public ICollection<TaskLabel> TaskLabels { get; set; } = new List<TaskLabel>();

		// Danh sách việc con (Checklist), bình luận, tệp đính kèm và nhật ký hoạt động
		public ICollection<TaskSubtask> Subtasks { get; set; } = new List<TaskSubtask>();
		public ICollection<TaskComment> Comments { get; set; } = new List<TaskComment>();
		public ICollection<TaskAttachment> Attachments { get; set; } = new List<TaskAttachment>();
		public ICollection<TaskActivity> Activities { get; set; } = new List<TaskActivity>();
	}
}