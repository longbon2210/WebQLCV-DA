using System.ComponentModel.DataAnnotations;

namespace WebQLCV_DA.Models
{
	public class RegisterViewModel
	{
		[Required(ErrorMessage = "Vui lòng nhập họ tên")]
		[MaxLength(100, ErrorMessage = "Họ và tên tối đa 100 ký tự")]
		public string FullName { get; set; } = string.Empty;

		[Required(ErrorMessage = "Vui lòng nhập email")]
		[EmailAddress(ErrorMessage = "Email không hợp lệ")]
		[MaxLength(150, ErrorMessage = "Email tối đa 150 ký tự")]
		public string Email { get; set; } = string.Empty;

		[Required(ErrorMessage = "Vui lòng nhập mật khẩu")]
		[MinLength(6, ErrorMessage = "Mật khẩu tối thiểu 6 ký tự")]
		[DataType(DataType.Password)]
		public string Password { get; set; } = string.Empty;

		[Required(ErrorMessage = "Vui lòng xác nhận mật khẩu")]
		[Compare("Password", ErrorMessage = "Mật khẩu xác nhận không khớp")]
		[DataType(DataType.Password)]
		public string ConfirmPassword { get; set; } = string.Empty;
	}

	public class LoginViewModel
	{
		[Required(ErrorMessage = "Vui lòng nhập email")]
		[EmailAddress(ErrorMessage = "Email không hợp lệ")]
		public string Email { get; set; } = string.Empty;

		[Required(ErrorMessage = "Vui lòng nhập mật khẩu")]
		[DataType(DataType.Password)]
		public string Password { get; set; } = string.Empty;

		public bool RememberMe { get; set; }
	}

	/// <summary>
	/// Model yêu cầu khôi phục mật khẩu khi người dùng quên mật khẩu.
	/// </summary>
	public class ForgotPasswordViewModel
	{
		[Required(ErrorMessage = "Vui lòng nhập email đã đăng ký")]
		[EmailAddress(ErrorMessage = "Email không hợp lệ")]
		public string Email { get; set; } = string.Empty;
	}

	/// <summary>
	/// Model đặt lại mật khẩu mới thông qua đường link khôi phục.
	/// </summary>
	public class ResetPasswordViewModel
	{
		[Required]
		[EmailAddress]
		public string Email { get; set; } = string.Empty;

		[Required]
		public string Token { get; set; } = string.Empty;

		[Required(ErrorMessage = "Vui lòng nhập mật khẩu mới")]
		[MinLength(6, ErrorMessage = "Mật khẩu mới tối thiểu 6 ký tự")]
		[DataType(DataType.Password)]
		public string NewPassword { get; set; } = string.Empty;

		[Required(ErrorMessage = "Vui lòng xác nhận mật khẩu mới")]
		[Compare("NewPassword", ErrorMessage = "Mật khẩu xác nhận không khớp")]
		[DataType(DataType.Password)]
		public string ConfirmPassword { get; set; } = string.Empty;
	}

	/// <summary>
	/// Model cập nhật thông tin hồ sơ cá nhân & cài đặt nhắc việc Telegram.
	/// </summary>
	public class ProfileViewModel
	{
		[Required(ErrorMessage = "Vui lòng nhập họ tên")]
		[MaxLength(100, ErrorMessage = "Họ và tên tối đa 100 ký tự")]
		public string FullName { get; set; } = string.Empty;

		public string Email { get; set; } = string.Empty;

		[MaxLength(50, ErrorMessage = "Telegram Chat ID tối đa 50 ký tự")]
		public string? TelegramChatId { get; set; }

		public bool EnableDailyDigest { get; set; } = true;
	}

	/// <summary>
	/// Model đổi mật khẩu người dùng đang đăng nhập.
	/// </summary>
	public class ChangePasswordViewModel
	{
		[Required(ErrorMessage = "Vui lòng nhập mật khẩu hiện tại")]
		[DataType(DataType.Password)]
		public string CurrentPassword { get; set; } = string.Empty;

		[Required(ErrorMessage = "Vui lòng nhập mật khẩu mới")]
		[MinLength(6, ErrorMessage = "Mật khẩu mới tối thiểu 6 ký tự")]
		[DataType(DataType.Password)]
		public string NewPassword { get; set; } = string.Empty;

		[Required(ErrorMessage = "Vui lòng xác nhận mật khẩu mới")]
		[Compare("NewPassword", ErrorMessage = "Mật khẩu xác nhận không khớp")]
		[DataType(DataType.Password)]
		public string ConfirmNewPassword { get; set; } = string.Empty;
	}

	/// <summary>
	/// ViewModel gộp hiển thị đồng thời cả Hồ sơ, Nhắc việc Telegram và form Đổi mật khẩu trên /Account/Profile.
	/// </summary>
	public class AccountProfilePageViewModel
	{
		public ProfileViewModel Profile { get; set; } = new();
		public ChangePasswordViewModel PasswordForm { get; set; } = new();
		public bool TelegramBotConfigured { get; set; }
	}
}