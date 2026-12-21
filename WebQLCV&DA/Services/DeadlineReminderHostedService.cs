using System.Net;
using Microsoft.EntityFrameworkCore;
using WebQLCV_DA.Data;
using WebQLCV_DA.Helpers;
using WebQLCV_DA.Models;

namespace WebQLCV_DA.Services
{
	/// <summary>
	/// Dịch vụ chạy ngầm (BackgroundService) định kỳ mỗi 15 phút để biến Web thành trợ lý chủ động:
	/// 1. Quét các công việc đến hạn Hôm nay / Ngày mai mà chưa xong -> Tạo thông báo chuông + Bắn Telegram.
	/// 2. Từ 7:00 sáng (giờ Việt Nam GMT+7), gửi bản Tóm tắt công việc đầu ngày (Daily Digest) mỗi ngày 1 lần.
	/// </summary>
	public class DeadlineReminderHostedService : BackgroundService
	{
		private readonly IServiceScopeFactory _scopeFactory;
		private readonly ILogger<DeadlineReminderHostedService> _logger;

		public DeadlineReminderHostedService(
			IServiceScopeFactory scopeFactory,
			ILogger<DeadlineReminderHostedService> logger)
		{
			_scopeFactory = scopeFactory;
			_logger = logger;
		}

		protected override async Task ExecuteAsync(CancellationToken stoppingToken)
		{
			// Đợi ứng dụng khởi động ổn định 20 giây trước lần quét đầu tiên
			try { await Task.Delay(TimeSpan.FromSeconds(20), stoppingToken); }
			catch (OperationCanceledException) { return; }

			while (!stoppingToken.IsCancellationRequested)
			{
				try
				{
					await ProcessRemindersAndDigestsAsync(stoppingToken);
				}
				catch (Exception ex)
				{
					_logger.LogWarning(ex, "Bỏ qua 1 chu kỳ quét nhắc hạn do lỗi kết nối tạm thời.");
				}

				try { await Task.Delay(TimeSpan.FromMinutes(15), stoppingToken); }
				catch (OperationCanceledException) { break; }
			}
		}

		private async Task ProcessRemindersAndDigestsAsync(CancellationToken ct)
		{
			using var scope = _scopeFactory.CreateScope();
			var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
			var notifier = scope.ServiceProvider.GetRequiredService<ExternalNotificationService>();

			var nowVn = TaskProjectHelper.NowVietnam();
			var todayVn = nowVn.Date;
			var tomorrowVn = todayVn.AddDays(1);

			// 1. Quét công việc đến hạn Hôm nay hoặc Ngày mai chưa gửi nhắc trong ngày hôm nay
			var candidateTasks = await db.TaskItems
				.Where(t => !t.IsArchived
							&& t.AssigneeId.HasValue
							&& t.DueDate.HasValue
							&& t.DueDate.Value >= todayVn
							&& t.DueDate.Value <= tomorrowVn)
				.Include(t => t.Column)
				.Include(t => t.Project)
				.Include(t => t.Assignee)
				.ToListAsync(ct);

			bool changed = false;
			foreach (var task in candidateTasks)
			{
				if (TaskProjectHelper.IsDoneColumn(task.Column))
					continue;

				// Nếu hôm nay (theo giờ VN) đã nhắc rồi thì không nhắc lại nữa
				if (task.LastDeadlineReminderUtc.HasValue &&
					TaskProjectHelper.ToVietnamTime(task.LastDeadlineReminderUtc.Value).Date == todayVn)
				{
					continue;
				}

				bool isDueToday = task.DueDate!.Value.Date == todayVn;
				string whenText = isDueToday ? "hôm nay" : "ngày mai";
				string msg = $"⏰ Nhắc hạn: \"{task.Title}\" ({task.Project?.Name}) đến hạn {whenText} ({task.DueDate.Value:dd/MM}).";

				db.Notifications.Add(new Notification
				{
					UserId = task.AssigneeId!.Value,
					Message = msg.Length > 300 ? msg[..297] + "..." : msg,
					LinkUrl = $"/Tasks/Details/{task.Id}"
				});

				task.LastDeadlineReminderUtc = DateTime.UtcNow;
				changed = true;

				if (!string.IsNullOrWhiteSpace(task.Assignee?.TelegramChatId))
				{
					await notifier.SendTelegramAsync(
						task.Assignee.TelegramChatId,
						$"<b>⏰ Nhắc hạn TaskFlow</b>\nCông việc: <b>{WebUtility.HtmlEncode(task.Title)}</b>\nDự án: {WebUtility.HtmlEncode(task.Project?.Name)}\nHạn chót: <b>{whenText} ({task.DueDate.Value:dd/MM/yyyy})</b>",
						ct);
				}
			}

			// 2. Bản tin Tóm tắt đầu ngày (Daily Digest) gửi từ 7h00 sáng giờ VN
			if (nowVn.Hour >= 7)
			{
				var usersForDigest = await db.Users
					.Where(u => u.EnableDailyDigest &&
								(!u.LastDigestSentDateVn.HasValue || u.LastDigestSentDateVn.Value < todayVn))
					.ToListAsync(ct);

				if (usersForDigest.Count > 0)
				{
					var userIds = usersForDigest.Select(u => u.Id).ToList();
					var activeTasks = await db.TaskItems
						.Where(t => !t.IsArchived && t.AssigneeId.HasValue && userIds.Contains(t.AssigneeId.Value))
						.Include(t => t.Column)
						.ToListAsync(ct);

					foreach (var user in usersForDigest)
					{
						var myOpen = activeTasks
							.Where(t => t.AssigneeId == user.Id && !TaskProjectHelper.IsDoneColumn(t.Column))
							.ToList();

						int dueToday = myOpen.Count(t => t.DueDate.HasValue && t.DueDate.Value.Date == todayVn);
						int overdue = myOpen.Count(t => t.DueDate.HasValue && t.DueDate.Value.Date < todayVn);

						user.LastDigestSentDateVn = todayVn;
						changed = true;

						if (dueToday == 0 && overdue == 0)
							continue;

						string summary = $"☀️ Chào ngày mới! Hôm nay bạn có {dueToday} việc đến hạn và {overdue} việc đang quá hạn.";
						db.Notifications.Add(new Notification
						{
							UserId = user.Id,
							Message = summary,
							LinkUrl = "/Tasks/MyTasks?hideDone=true"
						});

						if (!string.IsNullOrWhiteSpace(user.TelegramChatId))
						{
							await notifier.SendTelegramAsync(
								user.TelegramChatId,
								$"<b>☀️ Tóm tắt đầu ngày — TaskFlow</b>\nXin chào {WebUtility.HtmlEncode(user.FullName)}!\n• Đến hạn hôm nay: <b>{dueToday} việc</b>\n• Đang quá hạn: <b>{overdue} việc</b>",
								ct);
						}
					}
				}
			}

			if (changed)
			{
				await db.SaveChangesAsync(ct);
			}
		}
	}
}
