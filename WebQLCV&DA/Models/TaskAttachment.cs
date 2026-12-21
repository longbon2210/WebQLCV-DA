using System.ComponentModel.DataAnnotations;

namespace WebQLCV_DA.Models
{
	/// <summary>
	/// Tệp đính kèm (hình ảnh hóa đơn, chụp màn hình, PDF vé máy bay, tài liệu...) trên mỗi TaskItem.
	/// NOTE: File vật lý được lưu trong wwwroot/uploads/tasks với tên ngẫu nhiên để tránh ghi đè & tấn công Path Traversal.
	/// </summary>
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

		// Đường dẫn tương đối để mở trên trình duyệt (VD: /uploads/tasks/a1b2c3.jpg)
		[Required]
		[MaxLength(300)]
		public string FilePath { get; set; } = string.Empty;

		[MaxLength(100)]
		public string ContentType { get; set; } = "application/octet-stream";

		public long FileSizeBytes { get; set; }

		public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
	}
}
