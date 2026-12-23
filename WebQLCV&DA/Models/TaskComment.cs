using System.ComponentModel.DataAnnotations;

namespace WebQLCV_DA.Models
{
	public class TaskComment
	{
		[Key]
		public int Id { get; set; }

		public int TaskItemId { get; set; }
		public TaskItem? TaskItem { get; set; }

		public int UserId { get; set; }
		public User? User { get; set; }

		[Required(ErrorMessage = "Vui lòng nhập nội dung bình luận")]
		[MaxLength(2000)]
		public string Content { get; set; } = string.Empty;

		public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
	}
}
