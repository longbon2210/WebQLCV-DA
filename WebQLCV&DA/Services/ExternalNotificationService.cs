using System.Net;
using System.Net.Mail;
using System.Text;
using System.Text.Json;

namespace WebQLCV_DA.Services
{
	/// <summary>
	/// Dịch vụ gửi tin nhắn ra ngoài trang Web:
	/// 1. Gửi tin nhắn nhắc việc / tóm tắt đầu ngày qua Telegram Bot API (miễn phí, theo thời gian thực).
	/// 2. Gửi Email khôi phục mật khẩu qua SMTP (Gmail / Outlook / SMTP riêng).
	/// NOTE: Nếu chưa cấu hình SMTP trong appsettings.json, hệ thống vẫn chạy mượt không lỗi
	/// và ghi log kèm chế độ hiển thị link khôi phục khi chạy thử nghiệm.
	/// </summary>
	public class ExternalNotificationService
	{
		private readonly IHttpClientFactory _httpClientFactory;
		private readonly IConfiguration _config;
		private readonly ILogger<ExternalNotificationService> _logger;

		public ExternalNotificationService(
			IHttpClientFactory httpClientFactory,
			IConfiguration config,
			ILogger<ExternalNotificationService> logger)
		{
			_httpClientFactory = httpClientFactory;
			_config = config;
			_logger = logger;
		}

		public bool IsTelegramConfigured =>
			!string.IsNullOrWhiteSpace(_config["Notifications:TelegramBotToken"]);

		public bool IsSmtpConfigured =>
			!string.IsNullOrWhiteSpace(_config["Smtp:Host"]) &&
			!string.IsNullOrWhiteSpace(_config["Smtp:Username"]) &&
			!string.IsNullOrWhiteSpace(_config["Smtp:Password"]);

		/// <summary>
		/// Gửi tin nhắn nhắc hạn công việc trực tiếp tới Telegram của người dùng thông qua Chat ID.
		/// </summary>
		public async Task<bool> SendTelegramAsync(string? chatId, string message, CancellationToken ct = default)
		{
			var botToken = _config["Notifications:TelegramBotToken"];
			if (string.IsNullOrWhiteSpace(botToken) || string.IsNullOrWhiteSpace(chatId))
				return false;

			try
			{
				var client = _httpClientFactory.CreateClient();
				var url = $"https://api.telegram.org/bot{botToken.Trim()}/sendMessage";
				var payload = JsonSerializer.Serialize(new
				{
					chat_id = chatId.Trim(),
					text = message,
					parse_mode = "HTML",
					disable_web_page_preview = true
				});

				using var content = new StringContent(payload, Encoding.UTF8, "application/json");
				using var resp = await client.PostAsync(url, content, ct);
				return resp.IsSuccessStatusCode;
			}
			catch (Exception ex)
			{
				_logger.LogWarning(ex, "Không thể gửi tin nhắn Telegram tới ChatId {ChatId}", chatId);
				return false;
			}
		}

		/// <summary>
		/// Gửi Email HTML (phục vụ Quên mật khẩu). Trả về true nếu gửi SMTP thật thành công.
		/// </summary>
		public async Task<bool> SendEmailAsync(string toEmail, string subject, string htmlBody)
		{
			if (!IsSmtpConfigured)
			{
				_logger.LogInformation("[DEV EMAIL] Tới: {Email} | Chủ đề: {Subject}", toEmail, subject);
				return false;
			}

			try
			{
				var host = _config["Smtp:Host"]!;
				var port = int.TryParse(_config["Smtp:Port"], out var p) ? p : 587;
				var username = _config["Smtp:Username"]!;
				var password = _config["Smtp:Password"]!;
				var fromName = _config["Smtp:FromName"] ?? "TaskFlow";

				using var smtp = new SmtpClient(host, port)
				{
					Credentials = new NetworkCredential(username, password),
					EnableSsl = true
				};

				using var mail = new MailMessage
				{
					From = new MailAddress(username, fromName, Encoding.UTF8),
					Subject = subject,
					Body = htmlBody,
					IsBodyHtml = true,
					BodyEncoding = Encoding.UTF8,
					SubjectEncoding = Encoding.UTF8
				};
				mail.To.Add(toEmail);

				await smtp.SendMailAsync(mail);
				return true;
			}
			catch (Exception ex)
			{
				_logger.LogWarning(ex, "Lỗi gửi SMTP Email tới {Email}", toEmail);
				return false;
			}
		}
	}
}
