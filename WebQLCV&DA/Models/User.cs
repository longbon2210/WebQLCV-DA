using System.ComponentModel.DataAnnotations;

namespace WebQLCV_DA.Models
{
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

		[MaxLength(128)]
		public string? PasswordResetTokenHash { get; set; }

		public DateTime? PasswordResetExpiryUtc { get; set; }

		[MaxLength(50)]
		public string? TelegramChatId { get; set; }

		public bool EnableDailyDigest { get; set; } = true;

		public DateTime? LastDigestSentDateVn { get; set; }

		public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
	}
}