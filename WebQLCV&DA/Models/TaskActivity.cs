using System.ComponentModel.DataAnnotations;

namespace WebQLCV_DA.Models
{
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
