using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebQLCV_DA.Data;
using WebQLCV_DA.Models;

namespace WebQLCV_DA.Controllers
{
	[Authorize]
	public class WorkspacesController : Controller
	{
		private readonly AppDbContext _context;

		public WorkspacesController(AppDbContext context)
		{
			_context = context;
		}

		private int GetCurrentUserId()
		{
			var idStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
			return int.TryParse(idStr, out var id) ? id : 0;
		}

		// Danh sách Workspace của tôi
		public async Task<IActionResult> Index()
		{
			var userId = GetCurrentUserId();
			var workspaces = await _context.WorkspaceMembers
				.Where(wm => wm.UserId == userId)
				.Include(wm => wm.Workspace)
					.ThenInclude(w => w!.Members)
				.Include(wm => wm.Workspace)
					.ThenInclude(w => w!.Projects)
				.OrderByDescending(wm => wm.Workspace!.CreatedAt)
				.ToListAsync();

			return View(workspaces);
		}

		// Tạo Workspace
		[HttpGet]
		public IActionResult Create() => View();

		[HttpPost]
		[ValidateAntiForgeryToken]
		public async Task<IActionResult> Create(Workspace model)
		{
			ModelState.Remove(nameof(Workspace.InviteCode));
			if (!ModelState.IsValid)
				return View(model);

			var userId = GetCurrentUserId();
			var workspace = new Workspace
			{
				Name = model.Name.Trim(),
				Description = model.Description?.Trim(),
				OwnerId = userId,
				InviteCode = Guid.NewGuid().ToString("N")[..8].ToUpper()
			};

			_context.Workspaces.Add(workspace);
			await _context.SaveChangesAsync();

			// Tự động thêm người tạo vào bảng thành viên với quyền Owner
			_context.WorkspaceMembers.Add(new WorkspaceMember
			{
				WorkspaceId = workspace.Id,
				UserId = userId,
				Role = WorkspaceRole.Owner
			});
			await _context.SaveChangesAsync();

			return RedirectToAction(nameof(Details), new { id = workspace.Id });
		}

		// Chi tiết Workspace & Danh sách thành viên
		public async Task<IActionResult> Details(int id)
		{
			var userId = GetCurrentUserId();
			var workspace = await _context.Workspaces
				.Include(w => w.Members)
					.ThenInclude(m => m.User)
				.Include(w => w.Projects)
					.ThenInclude(p => p.Members)
				.FirstOrDefaultAsync(w => w.Id == id);

			if (workspace == null)
				return NotFound();

			var currentMember = workspace.Members.FirstOrDefault(m => m.UserId == userId);
			if (currentMember == null)
				return Forbid();

			var visibleProjects = workspace.Projects
				.Where(p => !p.IsPrivate || p.Members.Any(m => m.UserId == userId))
				.OrderByDescending(p => p.CreatedAt)
				.ToList();

			ViewBag.CurrentRole = currentMember.Role;
			ViewBag.CurrentUserId = userId;
			ViewBag.Projects = visibleProjects;
			return View(workspace);
		}

		// Sửa thông tin Workspace (Chỉ Owner/Admin)
		[HttpGet]
		public async Task<IActionResult> Edit(int id)
		{
			var userId = GetCurrentUserId();
			var member = await _context.WorkspaceMembers
				.Include(m => m.Workspace)
				.FirstOrDefaultAsync(m => m.WorkspaceId == id && m.UserId == userId);

			if (member == null || member.Workspace == null)
				return NotFound();

			if (member.Role != WorkspaceRole.Owner && member.Role != WorkspaceRole.Admin)
				return Forbid();

			return View(member.Workspace);
		}

		[HttpPost]
		[ValidateAntiForgeryToken]
		public async Task<IActionResult> Edit(int id, Workspace model)
		{
			var userId = GetCurrentUserId();
			var member = await _context.WorkspaceMembers
				.Include(m => m.Workspace)
				.FirstOrDefaultAsync(m => m.WorkspaceId == id && m.UserId == userId);

			if (member == null || member.Workspace == null)
				return NotFound();

			if (member.Role != WorkspaceRole.Owner && member.Role != WorkspaceRole.Admin)
				return Forbid();

			ModelState.Remove(nameof(Workspace.InviteCode));
			if (!ModelState.IsValid)
				return View(model);

			member.Workspace.Name = model.Name.Trim();
			member.Workspace.Description = model.Description?.Trim();
			await _context.SaveChangesAsync();

			TempData["Success"] = "Đã cập nhật Workspace.";
			return RedirectToAction(nameof(Details), new { id });
		}

		// Xóa Workspace (Chỉ Owner)
		[HttpPost]
		[ValidateAntiForgeryToken]
		public async Task<IActionResult> Delete(int id)
		{
			var userId = GetCurrentUserId();
			var workspace = await _context.Workspaces.FirstOrDefaultAsync(w => w.Id == id);
			if (workspace == null)
				return NotFound();

			if (workspace.OwnerId != userId)
				return Forbid();

			_context.Workspaces.Remove(workspace);
			await _context.SaveChangesAsync();

			TempData["Success"] = "Đã xóa Workspace.";
			return RedirectToAction(nameof(Index));
		}

		// Mời thành viên bằng Email (Chỉ Owner/Admin)
		[HttpPost]
		[ValidateAntiForgeryToken]
		public async Task<IActionResult> AddMember(int workspaceId, string email, WorkspaceRole role)
		{
			var currentUserId = GetCurrentUserId();
			var currentMember = await _context.WorkspaceMembers
				.FirstOrDefaultAsync(m => m.WorkspaceId == workspaceId && m.UserId == currentUserId);

			if (currentMember == null || (currentMember.Role != WorkspaceRole.Owner && currentMember.Role != WorkspaceRole.Admin))
				return Forbid();

			if (role == WorkspaceRole.Owner)
				role = WorkspaceRole.Admin; // Không cấp trùng quyền Owner

			var normalizedEmail = (email ?? string.Empty).Trim().ToLower();
			var targetUser = await _context.Users.FirstOrDefaultAsync(u => u.Email == normalizedEmail);
			if (targetUser == null)
			{
				TempData["Error"] = "Không tìm thấy tài khoản với email này. Người dùng cần đăng ký tài khoản trước.";
				return RedirectToAction(nameof(Details), new { id = workspaceId });
			}

			var alreadyExists = await _context.WorkspaceMembers
				.AnyAsync(m => m.WorkspaceId == workspaceId && m.UserId == targetUser.Id);
			if (alreadyExists)
			{
				TempData["Error"] = "Người dùng này đã ở trong Workspace.";
				return RedirectToAction(nameof(Details), new { id = workspaceId });
			}

			_context.WorkspaceMembers.Add(new WorkspaceMember
			{
				WorkspaceId = workspaceId,
				UserId = targetUser.Id,
				Role = role
			});
			await _context.SaveChangesAsync();

			TempData["Success"] = $"Đã thêm {targetUser.FullName} vào Workspace.";
			return RedirectToAction(nameof(Details), new { id = workspaceId });
		}

		// Đổi vai trò thành viên (Chỉ Owner/Admin)
		[HttpPost]
		[ValidateAntiForgeryToken]
		public async Task<IActionResult> ChangeRole(int workspaceId, int memberId, WorkspaceRole role)
		{
			var currentUserId = GetCurrentUserId();
			var currentMember = await _context.WorkspaceMembers
				.FirstOrDefaultAsync(m => m.WorkspaceId == workspaceId && m.UserId == currentUserId);

			if (currentMember == null || (currentMember.Role != WorkspaceRole.Owner && currentMember.Role != WorkspaceRole.Admin))
				return Forbid();

			var targetMember = await _context.WorkspaceMembers
				.FirstOrDefaultAsync(m => m.Id == memberId && m.WorkspaceId == workspaceId);

			if (targetMember == null || targetMember.Role == WorkspaceRole.Owner || role == WorkspaceRole.Owner)
				return BadRequest();

			// NOTE: Chặn Admin tự hạ quyền chính mình dẫn đến mất quyền quản lý Workspace
			if (targetMember.UserId == currentUserId)
			{
				TempData["Error"] = "Bạn không thể tự thay đổi vai trò của chính mình.";
				return RedirectToAction(nameof(Details), new { id = workspaceId });
			}

			targetMember.Role = role;
			await _context.SaveChangesAsync();

			TempData["Success"] = "Đã cập nhật quyền thành viên.";
			return RedirectToAction(nameof(Details), new { id = workspaceId });
		}

		// Xóa thành viên hoặc tự rời Workspace
		[HttpPost]
		[ValidateAntiForgeryToken]
		public async Task<IActionResult> RemoveMember(int workspaceId, int memberId)
		{
			var currentUserId = GetCurrentUserId();
			var currentMember = await _context.WorkspaceMembers
				.FirstOrDefaultAsync(m => m.WorkspaceId == workspaceId && m.UserId == currentUserId);

			var targetMember = await _context.WorkspaceMembers
				.FirstOrDefaultAsync(m => m.Id == memberId && m.WorkspaceId == workspaceId);

			if (currentMember == null || targetMember == null)
				return NotFound();

			if (targetMember.Role == WorkspaceRole.Owner)
			{
				TempData["Error"] = "Không thể xóa chủ sở hữu (Owner) khỏi Workspace.";
				return RedirectToAction(nameof(Details), new { id = workspaceId });
			}

			bool isSelf = targetMember.UserId == currentUserId;
			bool isManager = currentMember.Role == WorkspaceRole.Owner || currentMember.Role == WorkspaceRole.Admin;
			if (!isSelf && !isManager)
				return Forbid();

			_context.WorkspaceMembers.Remove(targetMember);
			await _context.SaveChangesAsync();

			if (isSelf)
			{
				TempData["Success"] = "Bạn đã rời khỏi Workspace.";
				return RedirectToAction(nameof(Index));
			}

			TempData["Success"] = "Đã xóa thành viên khỏi Workspace.";
			return RedirectToAction(nameof(Details), new { id = workspaceId });
		}

		// Tham gia bằng mã mời / link mời
		[HttpGet]
		[HttpPost]
		public async Task<IActionResult> Join(string code)
		{
			if (string.IsNullOrWhiteSpace(code))
			{
				TempData["Error"] = "Mã mời không hợp lệ.";
				return RedirectToAction(nameof(Index));
			}

			var normalizedCode = code.Trim().ToUpper();
			var workspace = await _context.Workspaces.FirstOrDefaultAsync(w => w.InviteCode == normalizedCode);
			if (workspace == null)
			{
				TempData["Error"] = "Không tìm thấy Workspace với mã mời này.";
				return RedirectToAction(nameof(Index));
			}

			var userId = GetCurrentUserId();
			var exists = await _context.WorkspaceMembers
				.AnyAsync(m => m.WorkspaceId == workspace.Id && m.UserId == userId);

			if (!exists)
			{
				_context.WorkspaceMembers.Add(new WorkspaceMember
				{
					WorkspaceId = workspace.Id,
					UserId = userId,
					Role = WorkspaceRole.Member
				});
				await _context.SaveChangesAsync();
				TempData["Success"] = $"Bạn đã tham gia Workspace '{workspace.Name}'.";
			}

			return RedirectToAction(nameof(Details), new { id = workspace.Id });
		}
	}
}