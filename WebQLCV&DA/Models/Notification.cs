using System.ComponentModel.DataAnnotations;

namespace WebQLCV_DA.Models
{
	/// <summary>
	/// Thông báo trong ứng dụng (hiển thị ở icon chuông trên thanh điều hướng).
	/// </summary>
	public class Notification
	{
		[Key]
		public int Id { get; set; }

		// Người nhận thông báo
		public int UserId { get; set; }
		public User? User { get; set; }

		// Nội dung thông báo ngắn gọn hiển thị trong danh sách chuông
		[Required]
		[MaxLength(300)]
		public string Message { get; set; } = string.Empty;

		// Đường dẫn nội bộ chuyển tới khi người dùng bấm vào thông báo (VD: /Tasks/Details/4)
		[MaxLength(250)]
		public string? LinkUrl { get; set; }

		// Đánh dấu đã đọc hay chưa để tính số badge đỏ trên chuông
		public bool IsRead { get; set; } = false;

		public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
	}
}
