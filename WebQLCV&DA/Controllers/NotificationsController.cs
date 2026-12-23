using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebQLCV_DA.Data;
using WebQLCV_DA.Helpers;

namespace WebQLCV_DA.Controllers
{
	[Authorize]
	public class NotificationsController : Controller
	{
		private readonly AppDbContext _context;

		public NotificationsController(AppDbContext context)
		{
			_context = context;
		}

		private int GetCurrentUserId()
		{
			var idStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
			return int.TryParse(idStr, out var id) ? id : 0;
		}

		[HttpGet]
		public async Task<IActionResult> Index()
		{
			var userId = GetCurrentUserId();
			var all = await _context.Notifications
				.Where(n => n.UserId == userId)
				.OrderByDescending(n => n.CreatedAt)
				.Take(100)
				.ToListAsync();
			return View(all);
		}

		[HttpGet]
		public async Task<IActionResult> GetLatest()
		{
			var userId = GetCurrentUserId();

			var unreadCount = await _context.Notifications
				.CountAsync(n => n.UserId == userId && !n.IsRead);

			var rawItems = await _context.Notifications
				.Where(n => n.UserId == userId)
				.OrderByDescending(n => n.CreatedAt)
				.Take(12)
				.ToListAsync();

			var items = rawItems.Select(n => new
			{
				n.Id,
				n.Message,
				n.LinkUrl,
				n.IsRead,
				timeText = TaskProjectHelper.ToVietnamTime(n.CreatedAt).ToString("dd/MM HH:mm")
			}).ToList();

			return Json(new { unreadCount, items });
		}

		[HttpGet]
		public async Task<IActionResult> Open(int id)
		{
			var userId = GetCurrentUserId();
			var notif = await _context.Notifications
				.FirstOrDefaultAsync(n => n.Id == id && n.UserId == userId);

			if (notif == null)
				return RedirectToAction("Index", "Workspaces");

			if (!notif.IsRead)
			{
				notif.IsRead = true;
				await _context.SaveChangesAsync();
			}

			if (!string.IsNullOrEmpty(notif.LinkUrl) && Url.IsLocalUrl(notif.LinkUrl))
				return Redirect(notif.LinkUrl);

			return RedirectToAction("Index", "Workspaces");
		}

		[HttpPost]
		[ValidateAntiForgeryToken]
		public async Task<IActionResult> MarkAllRead()
		{
			var userId = GetCurrentUserId();
			var unread = await _context.Notifications
				.Where(n => n.UserId == userId && !n.IsRead)
				.ToListAsync();

			if (unread.Any())
			{
				foreach (var n in unread) n.IsRead = true;
				await _context.SaveChangesAsync();
			}

			return Ok(new { success = true });
		}
	}
}
