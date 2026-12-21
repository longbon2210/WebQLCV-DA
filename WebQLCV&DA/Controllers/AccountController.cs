using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebQLCV_DA.Data;
using WebQLCV_DA.Models;
using WebQLCV_DA.Services;

namespace WebQLCV_DA.Controllers
{
	public class AccountController : Controller
	{
		private readonly AppDbContext _context;
		private readonly ExternalNotificationService _notifier;
		private readonly PasswordHasher<User> _passwordHasher = new();

		public AccountController(AppDbContext context, ExternalNotificationService notifier)
		{
			_context = context;
			_notifier = notifier;
		}

		// Helper dùng chung để cấp/làm mới Cookie đăng nhập (dùng cho cả Login và UpdateProfile)
		private async Task SignInUserAsync(User user, bool isPersistent)
		{
			var claims = new List<Claim>
			{
				new(ClaimTypes.NameIdentifier, user.Id.ToString()),
				new(ClaimTypes.Name, user.FullName),
				new(ClaimTypes.Email, user.Email)
			};

			var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
			await HttpContext.SignInAsync(
				CookieAuthenticationDefaults.AuthenticationScheme,
				new ClaimsPrincipal(identity),
				new AuthenticationProperties { IsPersistent = isPersistent });
		}

		private static string ComputeSha256(string raw)
		{
			var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(raw));
			return Convert.ToHexString(bytes);
		}

		[HttpGet]
		public IActionResult Register()
		{
			if (User.Identity?.IsAuthenticated == true)
				return RedirectToAction("Index", "Home");
			return View();
		}

		[HttpPost]
		[ValidateAntiForgeryToken]
		public async Task<IActionResult> Register(RegisterViewModel model)
		{
			if (!ModelState.IsValid)
				return View(model);

			var normalizedEmail = model.Email.Trim().ToLower();
			var exists = await _context.Users.AnyAsync(u => u.Email == normalizedEmail);
			if (exists)
			{
				ModelState.AddModelError("Email", "Email này đã được đăng ký.");
				return View(model);
			}

			var user = new User
			{
				FullName = model.FullName.Trim(),
				Email = normalizedEmail
			};
			user.PasswordHash = _passwordHasher.HashPassword(user, model.Password);

			_context.Users.Add(user);
			await _context.SaveChangesAsync();

			TempData["SuccessMessage"] = "Đăng ký thành công! Vui lòng đăng nhập.";
			return RedirectToAction(nameof(Login));
		}

		[HttpGet]
		public IActionResult Login(string? returnUrl = null)
		{
			if (User.Identity?.IsAuthenticated == true)
				return RedirectToAction("Index", "Home");

			ViewBag.ReturnUrl = returnUrl;
			return View();
		}

		[HttpPost]
		[ValidateAntiForgeryToken]
		public async Task<IActionResult> Login(LoginViewModel model, string? returnUrl = null)
		{
			ViewBag.ReturnUrl = returnUrl;
			if (!ModelState.IsValid)
				return View(model);

			var normalizedEmail = model.Email.Trim().ToLower();
			var user = await _context.Users.FirstOrDefaultAsync(u => u.Email == normalizedEmail);

			if (user == null ||
				_passwordHasher.VerifyHashedPassword(user, user.PasswordHash, model.Password) == PasswordVerificationResult.Failed)
			{
				ModelState.AddModelError(string.Empty, "Email hoặc mật khẩu không đúng.");
				return View(model);
			}

			await SignInUserAsync(user, model.RememberMe);

			if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
				return Redirect(returnUrl);

			return RedirectToAction("Index", "Home");
		}

		// --- QUÊN MẬT KHẨU & ĐẶT LẠI MẬT KHẨU ---

		[HttpGet]
		public IActionResult ForgotPassword()
		{
			if (User.Identity?.IsAuthenticated == true)
				return RedirectToAction("Index", "Home");
			return View();
		}

		/// <summary>
		/// Tạo mã token khôi phục mật khẩu ngẫu nhiên 32 byte, chỉ lưu bản băm SHA256 vào DB (hạn 30 phút).
		/// Gửi link qua Email SMTP (hoặc Telegram nếu người dùng đã gắn Chat ID).
		/// Nếu máy chủ chưa cấu hình SMTP, cung cấp đường dẫn demo để dễ kiểm thử trên môi trường học tập.
		/// </summary>
		[HttpPost]
		[ValidateAntiForgeryToken]
		public async Task<IActionResult> ForgotPassword(ForgotPasswordViewModel model)
		{
			if (!ModelState.IsValid)
				return View(model);

			var normalizedEmail = model.Email.Trim().ToLower();
			var user = await _context.Users.FirstOrDefaultAsync(u => u.Email == normalizedEmail);

			// Luôn trả thông báo giống nhau để không lộ email nào đã đăng ký (chống User Enumeration)
			TempData["InfoMessage"] = "Nếu email tồn tại trên hệ thống, hướng dẫn đặt lại mật khẩu đã được gửi (hiệu lực 30 phút).";

			if (user != null)
			{
				var rawToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
				user.PasswordResetTokenHash = ComputeSha256(rawToken);
				user.PasswordResetExpiryUtc = DateTime.UtcNow.AddMinutes(30);
				await _context.SaveChangesAsync();

				var resetUrl = Url.Action(
					nameof(ResetPassword),
					"Account",
					new { email = user.Email, token = rawToken },
					Request.Scheme) ?? string.Empty;

				string htmlBody = $@"
					<div style='font-family:sans-serif;max-width:520px;line-height:1.6'>
						<h3>Khôi phục mật khẩu TaskFlow</h3>
						<p>Xin chào <b>{System.Net.WebUtility.HtmlEncode(user.FullName)}</b>,</p>
						<p>Bạn vừa yêu cầu đặt lại mật khẩu. Nhấn vào nút bên dưới (có hiệu lực trong 30 phút):</p>
						<p><a href='{resetUrl}' style='background:#2563eb;color:#fff;padding:10px 18px;border-radius:8px;text-decoration:none;display:inline-block'>Đặt lại mật khẩu mới</a></p>
						<p style='font-size:12px;color:#64748b'>Nếu bạn không yêu cầu, hãy bỏ qua email này.</p>
					</div>";

				bool sentEmail = await _notifier.SendEmailAsync(user.Email, "Đặt lại mật khẩu - TaskFlow", htmlBody);
				bool sentTelegram = false;
				if (!string.IsNullOrWhiteSpace(user.TelegramChatId))
				{
					sentTelegram = await _notifier.SendTelegramAsync(
						user.TelegramChatId,
						$"<b>🔐 Khôi phục mật khẩu TaskFlow</b>\nLink đặt lại mật khẩu của bạn (30 phút):\n{resetUrl}");
				}

				// Khi chưa cấu hình SMTP/Telegram trên server dev/đồ án, hiện link trực tiếp để test luồng trọn vẹn
				if (!sentEmail && !sentTelegram && !_notifier.IsSmtpConfigured)
				{
					TempData["DemoResetUrl"] = resetUrl;
				}
			}

			return RedirectToAction(nameof(ForgotPassword));
		}

		[HttpGet]
		public IActionResult ResetPassword(string? email, string? token)
		{
			if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(token))
			{
				TempData["ErrorMessage"] = "Đường dẫn đặt lại mật khẩu không hợp lệ.";
				return RedirectToAction(nameof(Login));
			}

			return View(new ResetPasswordViewModel
			{
				Email = email.Trim(),
				Token = token.Trim()
			});
		}

		[HttpPost]
		[ValidateAntiForgeryToken]
		public async Task<IActionResult> ResetPassword(ResetPasswordViewModel model)
		{
			if (!ModelState.IsValid)
				return View(model);

			var normalizedEmail = model.Email.Trim().ToLower();
			var user = await _context.Users.FirstOrDefaultAsync(u => u.Email == normalizedEmail);
			var incomingHash = ComputeSha256(model.Token.Trim());

			if (user == null ||
				string.IsNullOrEmpty(user.PasswordResetTokenHash) ||
				!CryptographicOperations.FixedTimeEquals(
					Encoding.ASCII.GetBytes(user.PasswordResetTokenHash),
					Encoding.ASCII.GetBytes(incomingHash)) ||
				!user.PasswordResetExpiryUtc.HasValue ||
				user.PasswordResetExpiryUtc.Value < DateTime.UtcNow)
			{
				ModelState.AddModelError(string.Empty, "Liên kết đặt lại mật khẩu không hợp lệ hoặc đã hết hạn (30 phút). Vui lòng yêu cầu lại.");
				return View(model);
			}

			user.PasswordHash = _passwordHasher.HashPassword(user, model.NewPassword);
			user.PasswordResetTokenHash = null;
			user.PasswordResetExpiryUtc = null;
			await _context.SaveChangesAsync();

			TempData["SuccessMessage"] = "Đặt lại mật khẩu thành công! Bạn có thể đăng nhập bằng mật khẩu mới.";
			return RedirectToAction(nameof(Login));
		}

		[HttpGet]
		public IActionResult AccessDenied()
		{
			ViewBag.StatusCode = 403;
			return View("~/Views/Shared/StatusCode.cshtml");
		}

		[HttpPost]
		[ValidateAntiForgeryToken]
		public async Task<IActionResult> Logout()
		{
			await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
			return RedirectToAction(nameof(Login));
		}

		// --- HỒ SƠ CÁ NHÂN, CÀI ĐẶT NHẮC VIỆC TELEGRAM & ĐỔI MẬT KHẨU ---

		[Authorize]
		[HttpGet]
		public async Task<IActionResult> Profile()
		{
			var idStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
			if (!int.TryParse(idStr, out var userId)) return Challenge();

			var user = await _context.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
			if (user == null) return NotFound();

			var vm = new AccountProfilePageViewModel
			{
				TelegramBotConfigured = _notifier.IsTelegramConfigured,
				Profile = new ProfileViewModel
				{
					FullName = user.FullName,
					Email = user.Email,
					TelegramChatId = user.TelegramChatId,
					EnableDailyDigest = user.EnableDailyDigest
				}
			};
			return View(vm);
		}

		[Authorize]
		[HttpPost]
		[ValidateAntiForgeryToken]
		public async Task<IActionResult> UpdateProfile(ProfileViewModel profile)
		{
			var idStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
			if (!int.TryParse(idStr, out var userId)) return Challenge();

			var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == userId);
			if (user == null) return NotFound();

			if (!ModelState.IsValid)
			{
				return View("Profile", new AccountProfilePageViewModel
				{
					TelegramBotConfigured = _notifier.IsTelegramConfigured,
					Profile = new ProfileViewModel
					{
						FullName = profile.FullName,
						Email = user.Email,
						TelegramChatId = profile.TelegramChatId,
						EnableDailyDigest = profile.EnableDailyDigest
					}
				});
			}

			user.FullName = profile.FullName.Trim();
			user.TelegramChatId = string.IsNullOrWhiteSpace(profile.TelegramChatId) ? null : profile.TelegramChatId.Trim();
			user.EnableDailyDigest = profile.EnableDailyDigest;
			await _context.SaveChangesAsync();

			// Làm mới ClaimTypes.Name trong Cookie để Sidebar cập nhật tên mới ngay lập tức
			var authResult = await HttpContext.AuthenticateAsync(CookieAuthenticationDefaults.AuthenticationScheme);
			bool isPersistent = authResult.Properties?.IsPersistent == true;
			await SignInUserAsync(user, isPersistent);

			TempData["ProfileSuccess"] = "Đã cập nhật thông tin cá nhân & cài đặt nhắc việc.";
			return RedirectToAction(nameof(Profile));
		}

		[Authorize]
		[HttpPost]
		[ValidateAntiForgeryToken]
		public async Task<IActionResult> TestTelegram()
		{
			var idStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
			if (!int.TryParse(idStr, out var userId)) return Challenge();

			var user = await _context.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
			if (user == null) return NotFound();

			if (string.IsNullOrWhiteSpace(user.TelegramChatId))
			{
				TempData["ProfileError"] = "Vui lòng nhập Telegram Chat ID và bấm Lưu trước khi gửi thử.";
				return RedirectToAction(nameof(Profile));
			}

			if (!_notifier.IsTelegramConfigured)
			{
				TempData["ProfileError"] = "Máy chủ chưa điền TelegramBotToken trong appsettings.json.";
				return RedirectToAction(nameof(Profile));
			}

			bool ok = await _notifier.SendTelegramAsync(
				user.TelegramChatId,
				$"✅ <b>Kết nối thành công!</b>\nXin chào {System.Net.WebUtility.HtmlEncode(user.FullName)}, TaskFlow sẽ nhắc hạn công việc cho bạn tại đây.");

			if (ok)
				TempData["ProfileSuccess"] = "Đã gửi tin nhắn thử nghiệm tới Telegram của bạn!";
			else
				TempData["ProfileError"] = "Không gửi được. Hãy chắc chắn bạn đã bấm Start với Bot và điền đúng Chat ID.";

			return RedirectToAction(nameof(Profile));
		}

		[Authorize]
		[HttpPost]
		[ValidateAntiForgeryToken]
		public async Task<IActionResult> ChangePassword(ChangePasswordViewModel passwordForm)
		{
			var idStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
			if (!int.TryParse(idStr, out var userId)) return Challenge();

			var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == userId);
			if (user == null) return NotFound();

			if (!ModelState.IsValid)
			{
				return View("Profile", new AccountProfilePageViewModel
				{
					TelegramBotConfigured = _notifier.IsTelegramConfigured,
					Profile = new ProfileViewModel
					{
						FullName = user.FullName,
						Email = user.Email,
						TelegramChatId = user.TelegramChatId,
						EnableDailyDigest = user.EnableDailyDigest
					},
					PasswordForm = passwordForm
				});
			}

			var verify = _passwordHasher.VerifyHashedPassword(user, user.PasswordHash, passwordForm.CurrentPassword);
			if (verify == PasswordVerificationResult.Failed)
			{
				ModelState.AddModelError("PasswordForm.CurrentPassword", "Mật khẩu hiện tại không đúng.");
				return View("Profile", new AccountProfilePageViewModel
				{
					TelegramBotConfigured = _notifier.IsTelegramConfigured,
					Profile = new ProfileViewModel
					{
						FullName = user.FullName,
						Email = user.Email,
						TelegramChatId = user.TelegramChatId,
						EnableDailyDigest = user.EnableDailyDigest
					},
					PasswordForm = passwordForm
				});
			}

			user.PasswordHash = _passwordHasher.HashPassword(user, passwordForm.NewPassword);
			await _context.SaveChangesAsync();

			TempData["PasswordSuccess"] = "Đã đổi mật khẩu thành công.";
			return RedirectToAction(nameof(Profile));
		}
	}
}
