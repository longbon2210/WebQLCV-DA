using System.ComponentModel.DataAnnotations;

namespace WebQLCV_DA.Models
{
	/// <summary>
	/// Tài khoản người dùng hệ thống TaskFlow.
	/// NOTE: Bổ sung các trường phục vụ khôi phục mật khẩu (PasswordReset*)
	/// và nhắc hạn công việc chủ động qua Telegram Bot mỗi ngày.
	/// </summary>
	public class User
	{
		[Key]
		public int Id { get; set; }

		[Required(ErrorMessage = "Vui lòng nhập họ và tên")]
		[MaxLength(100, ErrorMessage = "Họ và tên tối đa 100 ký tự")]
		public string FullName { get; set; } = string.Empty;

		[Required(ErrorMessage = "Vui lòng nhập email")]
		[EmailAddress(ErrorMessage = "Định dạng email không hợp lệ")]
		[MaxLength(150, ErrorMessage = "Email tối đa 150 ký tự")]
		public string Email { get; set; } = string.Empty;

		[Required]
		public string PasswordHash { get; set; } = string.Empty;

		public string? AvatarUrl { get; set; }

		// --- KHÔI PHỤC MẬT KHẨU (QUÊN MẬT KHẨU) ---
		// Mã băm token đặt lại mật khẩu (chỉ lưu bản hash SHA256 để an toàn nếu lộ DB)
		[MaxLength(128)]
		public string? PasswordResetTokenHash { get; set; }

		// Thời điểm hết hạn của mã khôi phục (UTC, mặc định hiệu lực 30 phút)
		public DateTime? PasswordResetExpiryUtc { get; set; }

		// --- NHẮC HẠN NGOÀI WEB QUA TELEGRAM & TÓM TẮT ĐẦU NGÀY ---
		// Chat ID Telegram cá nhân của người dùng để Bot bắn tin nhắc deadline miễn phí
		[MaxLength(50)]
		public string? TelegramChatId { get; set; }

		// Cho phép nhận bản tin tóm tắt công việc đầu ngày (Daily Digest)
		public bool EnableDailyDigest { get; set; } = true;

		// Lưu ngày gần nhất (theo giờ VN) đã gửi bản tóm tắt để không gửi trùng 2 lần/ngày
		public DateTime? LastDigestSentDateVn { get; set; }

		public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
	}
}