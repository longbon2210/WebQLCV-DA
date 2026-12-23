using System.Diagnostics;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebQLCV_DA.Data;
using WebQLCV_DA.Helpers;
using WebQLCV_DA.Models;

namespace WebQLCV_DA.Controllers
{
	public class HomeController : Controller
	{
		private readonly AppDbContext _context;

		public HomeController(AppDbContext context)
		{
			_context = context;
		}

		private int GetCurrentUserId()
		{
			var idStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
			return int.TryParse(idStr, out var id) ? id : 0;
		}

		[AllowAnonymous]
		public async Task<IActionResult> Index()
		{
			if (User.Identity?.IsAuthenticated != true)
			{
				return View("Welcome");
			}

			var userId = GetCurrentUserId();
			var today = TaskProjectHelper.TodayVietnam();

			var projects = await _context.Projects
				.Where(p => p.Workspace != null &&
							p.Workspace.Members.Any(wm => wm.UserId == userId) &&
							(!p.IsPrivate || p.Members.Any(pm => pm.UserId == userId)))
				.Include(p => p.Workspace)
				.OrderBy(p => p.Status)
				.ThenBy(p => p.Name)
				.ToListAsync();

			var projectIds = projects.Select(p => p.Id).ToList();

			var allTasks = projectIds.Count == 0
				? new List<TaskItem>()
				: await _context.TaskItems
					.Where(t => projectIds.Contains(t.ProjectId) && !t.IsArchived)
					.Include(t => t.Column)
					.Include(t => t.Subtasks)
					.ToListAsync();

			var myTasks = allTasks.Where(t => t.AssigneeId == userId).ToList();

			int myDone = myTasks.Count(t => TaskProjectHelper.IsDoneColumn(t.Column));
			int myOverdue = myTasks.Count(t => !TaskProjectHelper.IsDoneColumn(t.Column)
											&& t.DueDate.HasValue && t.DueDate.Value.Date < today);
			int myToday = myTasks.Count(t => !TaskProjectHelper.IsDoneColumn(t.Column)
										  && t.DueDate.HasValue && t.DueDate.Value.Date == today);
			int myOnTrack = myTasks.Count(t => !TaskProjectHelper.IsDoneColumn(t.Column)
											&& t.DueDate.HasValue && t.DueDate.Value.Date >= today);
			int myNoDate = myTasks.Count(t => !TaskProjectHelper.IsDoneColumn(t.Column)
										   && !t.DueDate.HasValue);

			var vm = new DashboardViewModel
			{
				UserFullName = User.Identity?.Name ?? "Bạn",
				MyPendingTasks = myTasks.Count - myDone,
				MyOverdueTasks = myOverdue,
				MyTodayTasks = myToday,
				MyDoneTasks = myDone,
				AccessibleProjectsCount = projects.Count,
				WorkStatusLabels = new List<string> { "Đã hoàn thành", "Đang làm (Đúng hạn)", "Quá hạn", "Chưa đặt hạn" },
				WorkStatusCounts = new List<int> { myDone, myOnTrack, myOverdue, myNoDate },
				WorkStatusColors = new List<string> { "#198754", "#3b82f6", "#dc2626", "#94a3b8" }
			};

			var projectMap = projects.ToDictionary(p => p.Id);
			foreach (var p in projects)
			{
				var projTasks = allTasks.Where(t => t.ProjectId == p.Id).ToList();
				int doneCount = projTasks.Count(t => TaskProjectHelper.IsDoneColumn(t.Column));
				int overdueCount = projTasks.Count(t => !TaskProjectHelper.IsDoneColumn(t.Column)
													 && t.DueDate.HasValue && t.DueDate.Value.Date < today);

				vm.Projects.Add(new DashboardProjectSummary
				{
					ProjectId = p.Id,
					ProjectName = p.Name,
					WorkspaceName = p.Workspace?.Name ?? string.Empty,
					Status = p.Status,
					TotalTasks = projTasks.Count,
					DoneTasks = doneCount,
					OverdueTasks = overdueCount
				});
			}

			vm.PriorityTasks = myTasks
				.Where(t => !TaskProjectHelper.IsDoneColumn(t.Column))
				.OrderBy(t => !t.DueDate.HasValue ? 3 : (t.DueDate.Value.Date < today ? 0 : (t.DueDate.Value.Date == today ? 1 : 2)))
				.ThenBy(t => t.DueDate ?? DateTime.MaxValue)
				.ThenByDescending(t => t.Priority)
				.Take(8)
				.Select(t => new DashboardTaskSummary
				{
					TaskId = t.Id,
					Title = t.Title,
					ProjectName = projectMap.TryGetValue(t.ProjectId, out var proj) ? proj.Name : string.Empty,
					ColumnName = t.Column?.Name ?? string.Empty,
					ColumnColor = t.Column?.Color ?? "#6c757d",
					Priority = t.Priority,
					DueDate = t.DueDate,
					IsOverdue = t.DueDate.HasValue && t.DueDate.Value.Date < today,
					IsToday = t.DueDate.HasValue && t.DueDate.Value.Date == today,
					SubtaskDone = t.Subtasks.Count(s => s.IsDone),
					SubtaskTotal = t.Subtasks.Count
				})
				.ToList();

			return View(vm);
		}

		[Authorize]
		public IActionResult Dashboard() => RedirectToAction(nameof(Index));

		[AllowAnonymous]
		public IActionResult Welcome() => View();

		[AllowAnonymous]
		public IActionResult Privacy()
		{
			return View();
		}

		[AllowAnonymous]
		[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
		public IActionResult Error()
		{
			return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
		}

		[AllowAnonymous]
		[ActionName("StatusCode")]
		[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
		public IActionResult HttpStatusCodePage(int code)
		{
			var accept = Request.Headers.Accept.ToString();
			if (accept.Contains("application/json", StringComparison.OrdinalIgnoreCase))
			{
				return StatusCode(code, new { error = $"HTTP {code}" });
			}

			ViewBag.StatusCode = code;
			return View("StatusCode");
		}
	}
}
