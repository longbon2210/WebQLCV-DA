using System.ComponentModel.DataAnnotations;

namespace WebQLCV_DA.Models
{
	/// <summary>
	/// Nhật ký hoạt động (Activity Log) của công việc: ghi nhận ai vừa tạo việc, chuyển cột,
	/// dời deadline, cập nhật chi phí hay tải tệp lên lúc mấy giờ để minh bạch khi làm việc nhóm.
	/// </summary>
	public class TaskActivity
	{
		[Key]
		public int Id { get; set; }

		public int TaskItemId { get; set; }
		public TaskItem? TaskItem { get; set; }

		public int UserId { get; set; }
		public User? User { get; set; }

		[Required]
		[MaxLength(400)]
		public string ActionText { get; set; } = string.Empty;

		public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
	}
}
