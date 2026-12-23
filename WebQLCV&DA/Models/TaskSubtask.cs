using System.ComponentModel.DataAnnotations;

namespace WebQLCV_DA.Models
{
	public class TaskSubtask
	{
		[Key]
		public int Id { get; set; }

		public int TaskItemId { get; set; }
		public TaskItem? TaskItem { get; set; }

		[Required(ErrorMessage = "Vui lòng nhập nội dung việc con")]
		[MaxLength(200)]
		public string Title { get; set; } = string.Empty;

		public bool IsDone { get; set; } = false;

		public int Position { get; set; }

		public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
	}
}
