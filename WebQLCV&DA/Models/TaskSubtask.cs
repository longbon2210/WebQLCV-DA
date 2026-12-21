using System.ComponentModel.DataAnnotations;

namespace WebQLCV_DA.Models
{
	/// <summary>
	/// Đại diện cho một đầu việc con (checklist item) thuộc về một TaskItem.
	/// </summary>
	public class TaskSubtask
	{
		[Key]
		public int Id { get; set; }

		// Khóa ngoại liên kết về công việc cha (TaskItem)
		public int TaskItemId { get; set; }
		public TaskItem? TaskItem { get; set; }

		[Required(ErrorMessage = "Vui lòng nhập nội dung việc con")]
		[MaxLength(200)]
		public string Title { get; set; } = string.Empty;

		// Trạng thái đã hoàn thành hay chưa (dùng cho checkbox checklist)
		public bool IsDone { get; set; } = false;

		// Thứ tự hiển thị trong danh sách checklist
		public int Position { get; set; }

		public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
	}
}
