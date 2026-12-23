using System.ComponentModel.DataAnnotations;

namespace WebQLCV_DA.Models
{
	public class TaskAttachment
	{
		[Key]
		public int Id { get; set; }

		public int TaskItemId { get; set; }
		public TaskItem? TaskItem { get; set; }

		public int UploadedById { get; set; }
		public User? UploadedBy { get; set; }

		[Required]
		[MaxLength(255)]
		public string OriginalFileName { get; set; } = string.Empty;

		[Required]
		[MaxLength(300)]
		public string FilePath { get; set; } = string.Empty;

		[MaxLength(100)]
		public string ContentType { get; set; } = "application/octet-stream";

		public long FileSizeBytes { get; set; }

		public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
	}
}
