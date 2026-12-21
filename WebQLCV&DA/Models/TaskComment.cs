using System.ComponentModel.DataAnnotations;

namespace WebQLCV_DA.Models
{
	/// <summary>
	/// Lưu bình luận trao đổi của thành viên ngay bên trong chi tiết một TaskItem.
	/// </summary>
	public class TaskComment
	{
		[Key]
		public int Id { get; set; }

		// Công việc được bình luận
		public int TaskItemId { get; set; }
		public TaskItem? TaskItem { get; set; }

		// Người viết bình luận
		public int UserId { get; set; }
		public User? User { get; set; }

		[Required(ErrorMessage = "Vui lòng nhập nội dung bình luận")]
		[MaxLength(2000)]
		public string Content { get; set; } = string.Empty;

		public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
	}
}
