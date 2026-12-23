using System.ComponentModel.DataAnnotations;

namespace WebQLCV_DA.Models
{
	public class Notification
	{
		[Key]
		public int Id { get; set; }

		public int UserId { get; set; }
		public User? User { get; set; }

		[Required]
		[MaxLength(300)]
		public string Message { get; set; } = string.Empty;

		[MaxLength(250)]
		public string? LinkUrl { get; set; }

		public bool IsRead { get; set; } = false;

		public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
	}
}
