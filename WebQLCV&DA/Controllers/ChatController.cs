using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Globalization;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using WebQLCV_DA.Data;
using WebQLCV_DA.Helpers;
using WebQLCV_DA.Models;

namespace WebQLCV_DA.Controllers
{
	[Authorize]
	public class ChatController : Controller
	{
		private readonly AppDbContext _context;
		private readonly IHttpClientFactory _httpClientFactory;
		private readonly IConfiguration _config;
		private readonly ILogger<ChatController> _logger;

		public ChatController(
			AppDbContext context,
			IHttpClientFactory httpClientFactory,
			IConfiguration config,
			ILogger<ChatController> logger)
		{
			_context = context;
			_httpClientFactory = httpClientFactory;
			_config = config;
			_logger = logger;
		}

		public sealed class ChatTurn
		{
			public string Role { get; set; } = "user";
			public string Text { get; set; } = string.Empty;
		}

		public sealed class ChatAskRequest
		{
			public string Message { get; set; } = string.Empty;
			public List<ChatTurn>? History { get; set; }
		}

		private sealed record ToolExecutionResult(object Payload, string? ActionUrl, string? ActionLabel);

		[HttpPost]
		[ValidateAntiForgeryToken]
		public async Task<IActionResult> Ask([FromBody] ChatAskRequest? request, CancellationToken ct)
		{
			var userMessage = request?.Message?.Trim();
			if (string.IsNullOrWhiteSpace(userMessage))
				return BadRequest(new { error = "Vui lòng nhập câu hỏi trước khi gửi." });

			if (userMessage.Length > 1000)
				userMessage = userMessage[..1000];

			var idStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
			if (!int.TryParse(idStr, out var userId))
				return Unauthorized();

			var (contextText, quickFallback) = await BuildUserContextAsync(userId, ct);

			var apiKey = _config["Ai:GeminiApiKey"]?.Trim();
			if (string.IsNullOrWhiteSpace(apiKey))
			{
				return Ok(new
				{
					reply = $"{quickFallback}\n\n⚙️ **Để bật trả lời AI thông minh:** Mở `appsettings.json` và điền `Ai:GeminiApiKey` (lấy miễn phí tại aistudio.google.com/apikey), sau đó khởi động lại web."
				});
			}

			var model = string.IsNullOrWhiteSpace(_config["Ai:GeminiModel"])
				? "gemini-3.1-flash-lite-preview"
				: _config["Ai:GeminiModel"]!.Trim();

			var systemPrompt =
				"Bạn là Trợ lý Công Việc TaskFlow. Trả lời bằng tiếng Việt tự nhiên, ngắn gọn, rõ ý, có thể dùng gạch đầu dòng và **in đậm**.\n" +
				"Bạn CÓ QUYỀN thực thi trực tiếp các thao tác thật trên tài khoản của người dùng thông qua các công cụ (tools): `create_workspace`, `create_project`, `create_task`, `complete_task`.\n" +
				"- Khi người dùng yêu cầu tạo không gian nhóm (workspace), tạo dự án (project), thêm công việc (task), hoặc đánh dấu hoàn thành một công việc và đã nêu rõ tên/nội dung, hãy GỌI NGAY công cụ tương ứng thay vì nói rằng bạn không làm được.\n" +
				"- Nếu người dùng chỉ nói chung chung kiểu 'tạo workspace mới' mà chưa nói tên, hãy hỏi ngắn gọn tên muốn đặt (hoặc gợi ý 1-2 tên).\n" +
				"- Chỉ dựa trên dữ liệu công việc thực tế bên dưới và kết quả công cụ trả về; không tự bịa công việc hoặc khẳng định đã tạo khi chưa gọi công cụ thành công.\n\n" +
				contextText;

			var contents = new List<object>();
			if (request?.History != null)
			{
				foreach (var turn in request.History.TakeLast(6))
				{
					var text = turn.Text?.Trim();
					if (string.IsNullOrWhiteSpace(text)) continue;
					if (text.Length > 800) text = text[..800];
					var role = string.Equals(turn.Role, "model", StringComparison.OrdinalIgnoreCase) ? "model" : "user";
					contents.Add(new { role, parts = new[] { new { text } } });
				}
			}
			contents.Add(new { role = "user", parts = new[] { new { text = userMessage } } });

			var tools = BuildToolDeclarations();
			string? lastActionUrl = null;
			string? lastActionLabel = null;

			try
			{
				var client = _httpClientFactory.CreateClient();
				client.Timeout = TimeSpan.FromSeconds(30);
				var endpoint = $"https://generativelanguage.googleapis.com/v1beta/models/{Uri.EscapeDataString(model)}:generateContent";

				// Tối đa 3 vòng gọi tool liên tiếp (VD: tạo Workspace -> tạo Project -> trả lời tổng hợp)
				for (int round = 0; round < 3; round++)
				{
					var payload = JsonSerializer.Serialize(new
					{
						system_instruction = new { parts = new[] { new { text = systemPrompt } } },
						contents,
						tools,
						generationConfig = new
						{
							temperature = 0.4,
							maxOutputTokens = 700
						}
					});

					using var httpReq = new HttpRequestMessage(HttpMethod.Post, endpoint);
					httpReq.Headers.Add("x-goog-api-key", apiKey);
					httpReq.Content = new StringContent(payload, Encoding.UTF8, "application/json");

					using var resp = await client.SendAsync(httpReq, ct);
					var body = await resp.Content.ReadAsStringAsync(ct);

					if (!resp.IsSuccessStatusCode)
					{
						_logger.LogWarning("Gemini API returned {StatusCode}: {Body}", (int)resp.StatusCode, body.Length > 300 ? body[..300] : body);
						var friendly = (int)resp.StatusCode switch
						{
							400 or 401 or 403 => "API Key Gemini chưa hợp lệ hoặc chưa có quyền gọi model. Hãy kiểm tra lại `Ai:GeminiApiKey` trong appsettings.json.",
							404 => $"Model AI `{model}` không còn khả dụng. Hãy đổi `Ai:GeminiModel` trong appsettings.json.",
							429 => "Gemini đang chạm giới hạn lượt gọi miễn phí (rate limit). Bạn đợi khoảng 30 giây rồi hỏi lại nhé.",
							_ => $"Không kết nối được tới Gemini AI (mã {(int)resp.StatusCode}). Bạn thử lại sau ít phút."
						};
						return Ok(new { reply = friendly, actionUrl = lastActionUrl, actionLabel = lastActionLabel });
					}

					using var doc = JsonDocument.Parse(body);
					if (!doc.RootElement.TryGetProperty("candidates", out var candidates) || candidates.GetArrayLength() == 0)
						break;

					var firstCandidate = candidates[0];
					if (!firstCandidate.TryGetProperty("content", out var contentEl) ||
						!contentEl.TryGetProperty("parts", out var partsEl))
						break;

					var functionCalls = new List<(string Name, string? Id, JsonElement Args)>();
					var textBuilder = new StringBuilder();

					foreach (var part in partsEl.EnumerateArray())
					{
						if (part.TryGetProperty("functionCall", out var fcEl) &&
							fcEl.TryGetProperty("name", out var nameEl))
						{
							var fnName = nameEl.GetString() ?? string.Empty;
							var fnId = fcEl.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.String
								? idEl.GetString()
								: null;
							var fnArgs = fcEl.TryGetProperty("args", out var argsEl) ? argsEl.Clone() : default;
							functionCalls.Add((fnName, fnId, fnArgs));
						}
						else if (part.TryGetProperty("text", out var textEl))
						{
							textBuilder.Append(textEl.GetString());
						}
					}

					if (functionCalls.Count == 0)
					{
						var finalReply = textBuilder.ToString().Trim();
						if (string.IsNullOrWhiteSpace(finalReply))
							finalReply = "Mình chưa tạo được câu trả lời phù hợp. Bạn thử diễn đạt lại câu hỏi nhé.";

						return Ok(new { reply = finalReply, actionUrl = lastActionUrl, actionLabel = lastActionLabel });
					}

					// Giữ nguyên turn model (kèm functionCall) và gửi lại kết quả thực thi cho Gemini tổng hợp
					contents.Add(JsonSerializer.Deserialize<JsonElement>(contentEl.GetRawText()));

					var responseParts = new List<object>();
					foreach (var (fnName, fnId, fnArgs) in functionCalls)
					{
						var exec = await ExecuteToolAsync(fnName, fnArgs, userId, ct);
						if (!string.IsNullOrWhiteSpace(exec.ActionUrl))
						{
							lastActionUrl = exec.ActionUrl;
							lastActionLabel = exec.ActionLabel;
						}

						var fnResp = new Dictionary<string, object>
						{
							["name"] = fnName,
							["response"] = exec.Payload
						};
						if (!string.IsNullOrWhiteSpace(fnId))
							fnResp["id"] = fnId;

						responseParts.Add(new { functionResponse = fnResp });
					}

					contents.Add(new { role = "user", parts = responseParts });
				}

				return Ok(new
				{
					reply = lastActionLabel != null
						? $"Đã hoàn tất yêu cầu của bạn! Bấm nút bên dưới để mở ngay."
						: "Mình đã xử lý xong nhưng chưa nhận được câu trả lời tổng hợp. Bạn kiểm tra lại danh sách nhé.",
					actionUrl = lastActionUrl,
					actionLabel = lastActionLabel
				});
			}
			catch (TaskCanceledException)
			{
				return Ok(new { reply = "Kết nối tới Gemini AI bị quá thời gian chờ. Bạn thử gửi lại câu hỏi nhé.", actionUrl = lastActionUrl, actionLabel = lastActionLabel });
			}
			catch (Exception ex)
			{
				_logger.LogWarning(ex, "Lỗi khi gọi Gemini API cho user {UserId}", userId);
				return Ok(new { reply = "Hiện không kết nối được tới máy chủ AI. Hãy kiểm tra mạng hoặc thử lại sau.", actionUrl = lastActionUrl, actionLabel = lastActionLabel });
			}
		}

		private static object[] BuildToolDeclarations()
		{
			return new object[]
			{
				new
				{
					function_declarations = new object[]
					{
						new
						{
							name = "create_workspace",
							description = "Tạo một Không gian nhóm (Workspace) mới thuộc quyền sở hữu của người dùng hiện tại.",
							parameters = new
							{
								type = "OBJECT",
								properties = new
								{
									name = new { type = "STRING", description = "Tên không gian nhóm (VD: Nhóm Marketing, Gia đình, Đồ án KTPM)" },
									description = new { type = "STRING", description = "Mô tả ngắn mục đích của không gian (tùy chọn)" }
								},
								required = new[] { "name" }
							}
						},
						new
						{
							name = "create_project",
							description = "Tạo một Dự án (Project) mới với bảng Kanban dựng sẵn trong một Workspace của người dùng.",
							parameters = new
							{
								type = "OBJECT",
								properties = new
								{
									name = new { type = "STRING", description = "Tên dự án mới" },
									workspaceName = new { type = "STRING", description = "Tên Workspace chứa dự án (tùy chọn, bỏ trống sẽ chọn Workspace gần nhất của người dùng)" },
									templateKey = new { type = "STRING", description = "Mẫu bảng: blank, travel, shop, student, hoặc family" },
									description = new { type = "STRING", description = "Mô tả ngắn dự án (tùy chọn)" }
								},
								required = new[] { "name" }
							}
						},
						new
						{
							name = "create_task",
							description = "Thêm một công việc (Task) mới cho người dùng hiện tại.",
							parameters = new
							{
								type = "OBJECT",
								properties = new
								{
									title = new { type = "STRING", description = "Tiêu đề công việc cần làm" },
									projectName = new { type = "STRING", description = "Tên dự án muốn lưu việc (tùy chọn, bỏ trống sẽ lưu vào Hộp thư việc cá nhân)" },
									dueDate = new { type = "STRING", description = "Ngày hạn chót định dạng yyyy-MM-dd (tùy chọn)" },
									priority = new { type = "STRING", description = "Mức ưu tiên: Low, Medium, High, hoặc Urgent" },
									estimatedCost = new { type = "NUMBER", description = "Chi phí dự kiến tính bằng VNĐ (tùy chọn)" }
								},
								required = new[] { "title" }
							}
						},
						new
						{
							name = "complete_task",
							description = "Đánh dấu hoàn thành một công việc đang mở bằng cách chuyển sang cột Hoàn thành (và tự sinh kỳ lặp mới nếu việc có cấu hình lặp lại).",
							parameters = new
							{
								type = "OBJECT",
								properties = new
								{
									taskTitle = new { type = "STRING", description = "Tên hoặc từ khóa của công việc cần đánh dấu xong" },
									projectName = new { type = "STRING", description = "Tên dự án chứa công việc (tùy chọn, dùng để phân biệt nếu trùng tên)" }
								},
								required = new[] { "taskTitle" }
							}
						}
					}
				}
			};
		}

		private async Task<ToolExecutionResult> ExecuteToolAsync(string name, JsonElement args, int userId, CancellationToken ct)
		{
			try
			{
				return name switch
				{
					"create_workspace" => await HandleCreateWorkspaceAsync(args, userId, ct),
					"create_project" => await HandleCreateProjectAsync(args, userId, ct),
					"create_task" => await HandleCreateTaskAsync(args, userId, ct),
					"complete_task" => await HandleCompleteTaskAsync(args, userId, ct),
					_ => new ToolExecutionResult(new { ok = false, error = $"Không hỗ trợ công cụ {name}." }, null, null)
				};
			}
			catch (Exception ex)
			{
				_logger.LogWarning(ex, "Lỗi thực thi AI tool {ToolName} cho user {UserId}", name, userId);
				return new ToolExecutionResult(new { ok = false, error = "Không thể lưu dữ liệu vào cơ sở dữ liệu." }, null, null);
			}
		}

		private async Task<ToolExecutionResult> HandleCreateWorkspaceAsync(JsonElement args, int userId, CancellationToken ct)
		{
			var name = GetStringArg(args, "name");
			if (string.IsNullOrWhiteSpace(name))
				return new ToolExecutionResult(new { ok = false, error = "Thiếu tên Workspace." }, null, null);

			if (name.Length > 100) name = name[..100];
			var description = GetStringArg(args, "description");
			if (description?.Length > 500) description = description[..500];

			var workspace = new Workspace
			{
				Name = name,
				Description = description,
				OwnerId = userId,
				InviteCode = Guid.NewGuid().ToString("N")[..8].ToUpper()
			};

			_context.Workspaces.Add(workspace);
			await _context.SaveChangesAsync(ct);

			_context.WorkspaceMembers.Add(new WorkspaceMember
			{
				WorkspaceId = workspace.Id,
				UserId = userId,
				Role = WorkspaceRole.Owner
			});
			await _context.SaveChangesAsync(ct);

			var url = $"/Workspaces/Details/{workspace.Id}";
			return new ToolExecutionResult(
				new { ok = true, workspaceId = workspace.Id, name = workspace.Name, inviteCode = workspace.InviteCode, url },
				url,
				$"Mở Workspace \"{workspace.Name}\"");
		}

		private async Task<ToolExecutionResult> HandleCreateProjectAsync(JsonElement args, int userId, CancellationToken ct)
		{
			var name = GetStringArg(args, "name");
			if (string.IsNullOrWhiteSpace(name))
				return new ToolExecutionResult(new { ok = false, error = "Thiếu tên dự án." }, null, null);

			if (name.Length > 150) name = name[..150];
			var description = GetStringArg(args, "description");
			if (description?.Length > 1000) description = description[..1000];
			var workspaceName = GetStringArg(args, "workspaceName");
			var templateKey = GetStringArg(args, "templateKey") ?? "blank";

			var eligibleWorkspaces = await _context.WorkspaceMembers
				.Where(wm => wm.UserId == userId && wm.Role != WorkspaceRole.Guest)
				.Include(wm => wm.Workspace)
				.Select(wm => wm.Workspace!)
				.OrderByDescending(w => w.CreatedAt)
				.ToListAsync(ct);

			Workspace? targetWs = null;
			if (!string.IsNullOrWhiteSpace(workspaceName))
			{
				targetWs = eligibleWorkspaces.FirstOrDefault(w =>
					w.Name.Equals(workspaceName, StringComparison.OrdinalIgnoreCase) ||
					w.Name.Contains(workspaceName, StringComparison.OrdinalIgnoreCase));
			}

			targetWs ??= eligibleWorkspaces.FirstOrDefault();
			if (targetWs == null)
			{
				targetWs = await EnsurePersonalWorkspaceAsync(userId, ct);
			}

			var project = new Project
			{
				WorkspaceId = targetWs.Id,
				CreatedById = userId,
				Name = name,
				Description = description,
				Status = ProjectStatus.Active
			};

			_context.Projects.Add(project);
			await _context.SaveChangesAsync(ct);

			_context.ProjectMembers.Add(new ProjectMember
			{
				ProjectId = project.Id,
				UserId = userId,
				Role = ProjectRole.PM
			});

			var template = ProjectTemplates.GetByKey(templateKey);
			for (int i = 0; i < template.Columns.Count; i++)
			{
				var (colName, colColor, isCompleted) = template.Columns[i];
				_context.BoardColumns.Add(new BoardColumn
				{
					ProjectId = project.Id,
					Name = colName,
					Color = colColor,
					Position = i + 1,
					IsCompletedColumn = isCompleted
				});
			}

			foreach (var (lblName, lblColor) in template.Labels)
			{
				_context.Labels.Add(new Label
				{
					ProjectId = project.Id,
					Name = lblName,
					Color = lblColor
				});
			}

			await _context.SaveChangesAsync(ct);

			var url = $"/Projects/Board/{project.Id}";
			return new ToolExecutionResult(
				new { ok = true, projectId = project.Id, name = project.Name, workspaceName = targetWs.Name, template = template.Title, url },
				url,
				$"Mở bảng \"{project.Name}\"");
		}

		private async Task<ToolExecutionResult> HandleCreateTaskAsync(JsonElement args, int userId, CancellationToken ct)
		{
			var title = GetStringArg(args, "title");
			if (string.IsNullOrWhiteSpace(title))
				return new ToolExecutionResult(new { ok = false, error = "Thiếu tiêu đề công việc." }, null, null);

			if (title.Length > 200) title = title[..200];
			var projectName = GetStringArg(args, "projectName");

			var accessibleProjects = await _context.Projects
				.Where(p => p.Workspace != null &&
							p.Workspace.Members.Any(wm => wm.UserId == userId && wm.Role != WorkspaceRole.Guest) &&
							(!p.IsPrivate || p.Members.Any(pm => pm.UserId == userId)))
				.Include(p => p.Columns)
				.ToListAsync(ct);

			Project? targetProject = null;
			if (!string.IsNullOrWhiteSpace(projectName))
			{
				targetProject = accessibleProjects.FirstOrDefault(p =>
					p.Name.Equals(projectName, StringComparison.OrdinalIgnoreCase) ||
					p.Name.Contains(projectName, StringComparison.OrdinalIgnoreCase));
			}

			targetProject ??= await EnsurePersonalInboxProjectAsync(userId, ct);

			var firstCol = targetProject.Columns
				.OrderBy(c => TaskProjectHelper.IsDoneColumn(c) ? 1 : 0)
				.ThenBy(c => c.Position)
				.FirstOrDefault();

			if (firstCol == null)
			{
				firstCol = new BoardColumn { ProjectId = targetProject.Id, Name = "Cần làm", Color = "#64748b", Position = 1 };
				_context.BoardColumns.Add(firstCol);
				await _context.SaveChangesAsync(ct);
			}

			DateTime? dueDate = null;
			var dueRaw = GetStringArg(args, "dueDate");
			if (!string.IsNullOrWhiteSpace(dueRaw) &&
				DateTime.TryParseExact(dueRaw, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedDue))
			{
				dueDate = parsedDue;
			}

			var priority = TaskPriority.Medium;
			var prioRaw = GetStringArg(args, "priority");
			if (!string.IsNullOrWhiteSpace(prioRaw) && Enum.TryParse<TaskPriority>(prioRaw, true, out var parsedPrio))
				priority = parsedPrio;

			decimal? estimatedCost = null;
			if (args.ValueKind == JsonValueKind.Object &&
				args.TryGetProperty("estimatedCost", out var costEl) &&
				costEl.ValueKind == JsonValueKind.Number &&
				costEl.TryGetDecimal(out var cVal) && cVal >= 0)
			{
				estimatedCost = cVal;
			}

			int maxPos = await _context.TaskItems
				.Where(t => t.ColumnId == firstCol.Id && !t.IsArchived)
				.Select(t => (int?)t.Position)
				.MaxAsync(ct) ?? 0;

			var task = new TaskItem
			{
				ProjectId = targetProject.Id,
				ColumnId = firstCol.Id,
				CreatedById = userId,
				AssigneeId = userId,
				Title = title,
				DueDate = dueDate,
				Priority = priority,
				EstimatedCost = estimatedCost,
				Position = maxPos + 1
			};

			_context.TaskItems.Add(task);
			await _context.SaveChangesAsync(ct);

			var url = $"/Tasks/Details/{task.Id}";
			return new ToolExecutionResult(
				new
				{
					ok = true,
					taskId = task.Id,
					title = task.Title,
					projectName = targetProject.Name,
					dueDate = task.DueDate?.ToString("dd/MM/yyyy"),
					priority = TaskProjectHelper.GetPriorityLabel(task.Priority),
					url
				},
				url,
				$"Xem việc \"{task.Title}\"");
		}

		private async Task<ToolExecutionResult> HandleCompleteTaskAsync(JsonElement args, int userId, CancellationToken ct)
		{
			var keyword = GetStringArg(args, "taskTitle");
			if (string.IsNullOrWhiteSpace(keyword))
				return new ToolExecutionResult(new { ok = false, error = "Thiếu tên công việc cần đánh dấu hoàn thành." }, null, null);

			var projectFilter = GetStringArg(args, "projectName");

			var accessibleTasks = await _context.TaskItems
				.Where(t => !t.IsArchived &&
							t.Project != null &&
							t.Project.Workspace != null &&
							t.Project.Workspace.Members.Any(wm => wm.UserId == userId && wm.Role != WorkspaceRole.Guest) &&
							(!t.Project.IsPrivate || t.Project.Members.Any(pm => pm.UserId == userId)))
				.Include(t => t.Column)
				.Include(t => t.Project!)
					.ThenInclude(p => p.Columns)
				.ToListAsync(ct);

			var openMatches = accessibleTasks
				.Where(t => !TaskProjectHelper.IsDoneColumn(t.Column))
				.Where(t => string.IsNullOrWhiteSpace(projectFilter) ||
							(t.Project != null && t.Project.Name.Contains(projectFilter, StringComparison.OrdinalIgnoreCase)))
				.Where(t => t.Title.Contains(keyword, StringComparison.OrdinalIgnoreCase))
				.OrderByDescending(t => t.Title.Equals(keyword, StringComparison.OrdinalIgnoreCase))
				.ThenByDescending(t => t.AssigneeId == userId)
				.ThenBy(t => t.DueDate ?? DateTime.MaxValue)
				.ToList();

			if (openMatches.Count == 0)
			{
				return new ToolExecutionResult(
					new { ok = false, error = $"Không tìm thấy công việc đang mở nào khớp với \"{keyword}\"." },
					null,
					null);
			}

			// Nếu có nhiều việc khớp mờ (không có việc khớp chính xác), hỏi lại người dùng để tránh đánh dấu nhầm
			if (openMatches.Count > 1 && !openMatches[0].Title.Equals(keyword, StringComparison.OrdinalIgnoreCase))
			{
				var candidates = openMatches.Take(5).Select(t => $"{t.Title} ({t.Project?.Name})").ToList();
				return new ToolExecutionResult(
					new { ok = false, ambiguous = true, error = "Có nhiều công việc khớp tên, hãy hỏi người dùng chọn chính xác 1 việc.", candidates },
					null,
					null);
			}

			var task = openMatches[0];
			var projectColumns = task.Project?.Columns ?? new List<BoardColumn>();
			var doneCol = projectColumns
				.Where(TaskProjectHelper.IsDoneColumn)
				.OrderBy(c => c.Position)
				.FirstOrDefault();

			if (doneCol == null)
			{
				return new ToolExecutionResult(
					new { ok = false, error = $"Dự án \"{task.Project?.Name}\" chưa có cột Hoàn thành nào." },
					null,
					null);
			}

			int maxPos = await _context.TaskItems
				.Where(t => t.ColumnId == doneCol.Id && !t.IsArchived)
				.Select(t => (int?)t.Position)
				.MaxAsync(ct) ?? 0;

			task.ColumnId = doneCol.Id;
			task.Position = maxPos + 1;

			_context.TaskActivities.Add(new TaskActivity
			{
				TaskItemId = task.Id,
				UserId = userId,
				ActionText = $"đã chuyển việc sang cột \"{doneCol.Name}\" qua Trợ lý AI"
			});

			string? nextRecurringDate = null;
			if (task.Recurrence != RecurrenceRule.None && !task.RecurrenceGenerated)
			{
				var firstOpenCol = projectColumns
					.OrderBy(c => TaskProjectHelper.IsDoneColumn(c) ? 1 : 0)
					.ThenBy(c => c.Position)
					.FirstOrDefault();

				if (firstOpenCol != null)
				{
					int firstColMaxPos = await _context.TaskItems
						.Where(t => t.ColumnId == firstOpenCol.Id && !t.IsArchived)
						.Select(t => (int?)t.Position)
						.MaxAsync(ct) ?? 0;

					var todayVn = TaskProjectHelper.TodayVietnam();
					DateTime nextDue = TaskProjectHelper.CalculateNextRecurringDate(task.DueDate, task.Recurrence, todayVn);
					DateTime? nextStart = null;
					if (task.StartDate.HasValue && task.DueDate.HasValue)
					{
						int spanDays = (task.DueDate.Value.Date - task.StartDate.Value.Date).Days;
						nextStart = nextDue.AddDays(-Math.Max(0, spanDays));
					}

					task.RecurrenceGenerated = true;
					_context.TaskItems.Add(new TaskItem
					{
						ProjectId = task.ProjectId,
						ColumnId = firstOpenCol.Id,
						CreatedById = userId,
						AssigneeId = task.AssigneeId,
						Title = task.Title,
						Description = task.Description,
						Priority = task.Priority,
						StartDate = nextStart,
						DueDate = nextDue,
						Recurrence = task.Recurrence,
						EstimatedCost = task.EstimatedCost,
						Position = firstColMaxPos + 1
					});
					nextRecurringDate = nextDue.ToString("dd/MM/yyyy");
				}
			}

			await _context.SaveChangesAsync(ct);

			var url = $"/Tasks/Details/{task.Id}";
			return new ToolExecutionResult(
				new
				{
					ok = true,
					taskId = task.Id,
					title = task.Title,
					projectName = task.Project?.Name,
					movedToColumn = doneCol.Name,
					nextRecurringDate,
					url
				},
				url,
				$"Xem việc \"{task.Title}\"");
		}

		private async Task<Workspace> EnsurePersonalWorkspaceAsync(int userId, CancellationToken ct)
		{
			var personalWs = await _context.Workspaces
				.FirstOrDefaultAsync(w => w.OwnerId == userId && w.IsPersonal, ct);

			if (personalWs != null) return personalWs;

			personalWs = new Workspace
			{
				Name = "Sổ cá nhân",
				Description = "Không gian lưu nhanh việc hàng ngày của riêng bạn.",
				OwnerId = userId,
				IsPersonal = true,
				InviteCode = Guid.NewGuid().ToString("N")[..8].ToUpper()
			};
			_context.Workspaces.Add(personalWs);
			await _context.SaveChangesAsync(ct);

			_context.WorkspaceMembers.Add(new WorkspaceMember
			{
				WorkspaceId = personalWs.Id,
				UserId = userId,
				Role = WorkspaceRole.Owner
			});
			await _context.SaveChangesAsync(ct);
			return personalWs;
		}

		private async Task<Project> EnsurePersonalInboxProjectAsync(int userId, CancellationToken ct)
		{
			var personalWs = await EnsurePersonalWorkspaceAsync(userId, ct);
			var inbox = await _context.Projects
				.Include(p => p.Columns)
				.FirstOrDefaultAsync(p => p.WorkspaceId == personalWs.Id, ct);

			if (inbox != null) return inbox;

			inbox = new Project
			{
				WorkspaceId = personalWs.Id,
				CreatedById = userId,
				Name = "Hộp thư việc cá nhân",
				Description = "Nơi lưu các đầu việc ghi nhanh trong ngày.",
				Status = ProjectStatus.Active
			};
			_context.Projects.Add(inbox);
			await _context.SaveChangesAsync(ct);

			_context.ProjectMembers.Add(new ProjectMember { ProjectId = inbox.Id, UserId = userId, Role = ProjectRole.PM });
			var cols = new List<BoardColumn>
			{
				new() { ProjectId = inbox.Id, Name = "Cần làm", Color = "#64748b", Position = 1, IsCompletedColumn = false },
				new() { ProjectId = inbox.Id, Name = "Đang làm", Color = "#2563eb", Position = 2, IsCompletedColumn = false },
				new() { ProjectId = inbox.Id, Name = "Hoàn thành", Color = "#198754", Position = 3, IsCompletedColumn = true }
			};
			_context.BoardColumns.AddRange(cols);
			await _context.SaveChangesAsync(ct);

			inbox.Columns = cols;
			return inbox;
		}

		private static string? GetStringArg(JsonElement args, string prop)
		{
			if (args.ValueKind != JsonValueKind.Object) return null;
			if (!args.TryGetProperty(prop, out var el) || el.ValueKind != JsonValueKind.String) return null;
			var val = el.GetString()?.Trim();
			return string.IsNullOrWhiteSpace(val) ? null : val;
		}

		private async Task<(string ContextText, string QuickFallback)> BuildUserContextAsync(int userId, CancellationToken ct)
		{
			var today = TaskProjectHelper.TodayVietnam();
			var userName = User.Identity?.Name ?? "Bạn";

			var workspaces = await _context.WorkspaceMembers
				.AsNoTracking()
				.Where(wm => wm.UserId == userId && wm.Workspace != null)
				.Include(wm => wm.Workspace)
				.Select(wm => new { wm.Workspace!.Name, wm.Role })
				.ToListAsync(ct);

			var projects = await _context.Projects
				.AsNoTracking()
				.Where(p => p.Workspace != null &&
							p.Workspace.Members.Any(wm => wm.UserId == userId) &&
							(!p.IsPrivate || p.Members.Any(pm => pm.UserId == userId)))
				.Include(p => p.Workspace)
				.OrderBy(p => p.Status)
				.ThenBy(p => p.Name)
				.ToListAsync(ct);

			var projectMap = projects.ToDictionary(p => p.Id, p => p);
			var projectIds = projects.Select(p => p.Id).ToList();

			var allTasks = projectIds.Count == 0
				? new List<TaskItem>()
				: await _context.TaskItems
					.AsNoTracking()
					.Where(t => projectIds.Contains(t.ProjectId) && !t.IsArchived)
					.Include(t => t.Column)
					.ToListAsync(ct);

			var myTasks = allTasks.Where(t => t.AssigneeId == userId).ToList();
			var activeMyTasks = myTasks.Where(t => !TaskProjectHelper.IsDoneColumn(t.Column)).ToList();

			int overdueCount = activeMyTasks.Count(t => t.DueDate.HasValue && t.DueDate.Value.Date < today);
			int todayCount = activeMyTasks.Count(t => t.DueDate.HasValue && t.DueDate.Value.Date == today);
			int doneCount = myTasks.Count - activeMyTasks.Count;

			var sb = new StringBuilder();
			sb.AppendLine($"Người dùng: {userName}");
			sb.AppendLine($"Hôm nay (GMT+7): {today:dd/MM/yyyy}");
			sb.AppendLine($"Tổng quan việc cá nhân: {activeMyTasks.Count} đang làm, {overdueCount} quá hạn, {todayCount} hạn hôm nay, {doneCount} đã xong.");

			if (workspaces.Count > 0)
			{
				sb.AppendLine("\nDanh sách Không gian nhóm (Workspaces): " + string.Join(", ", workspaces.Select(w => $"{w.Name} ({w.Role})")));
			}

			if (projects.Count > 0)
			{
				sb.AppendLine("\nDanh sách dự án đang tham gia:");
				foreach (var p in projects.Take(10))
				{
					var pTasks = allTasks.Where(t => t.ProjectId == p.Id).ToList();
					int pDone = pTasks.Count(t => TaskProjectHelper.IsDoneColumn(t.Column));
					decimal estCost = pTasks.Sum(t => t.EstimatedCost ?? 0);
					decimal actCost = pTasks.Sum(t => t.ActualCost ?? 0);
					var costNote = (estCost > 0 || actCost > 0) ? $" | Chi phí dự kiến {estCost:N0}đ / thực chi {actCost:N0}đ" : "";
					sb.AppendLine($"- {p.Name} ({p.Workspace?.Name}): {pDone}/{pTasks.Count} việc xong{costNote}");
				}
			}

			var topActive = activeMyTasks
				.OrderBy(t => t.DueDate.HasValue ? 0 : 1)
				.ThenBy(t => t.DueDate)
				.ThenByDescending(t => t.Priority)
				.Take(15)
				.ToList();

			if (topActive.Count > 0)
			{
				sb.AppendLine("\nTop công việc đang mở của người dùng:");
				foreach (var t in topActive)
				{
					var pName = projectMap.TryGetValue(t.ProjectId, out var proj) ? proj.Name : "Cá nhân";
					var due = t.DueDate.HasValue ? t.DueDate.Value.ToString("dd/MM/yyyy") : "Chưa đặt hạn";
					var tag = t.DueDate.HasValue && t.DueDate.Value.Date < today ? " [QUÁ HẠN]" :
							  t.DueDate.HasValue && t.DueDate.Value.Date == today ? " [HÔM NAY]" : "";
					var cost = t.EstimatedCost.HasValue ? $" | {t.EstimatedCost.Value:N0}đ" : "";
					sb.AppendLine($"- [{TaskProjectHelper.GetPriorityLabel(t.Priority)}] {t.Title} (Dự án: {pName}, Cột: {t.Column?.Name}, Hạn: {due}{tag}{cost})");
				}
			}

			var fallback =
				$"Chào **{userName}**! Hôm nay ({today:dd/MM/yyyy}) sổ của bạn đang có **{activeMyTasks.Count} việc đang mở** " +
				$"(**{overdueCount} quá hạn**, **{todayCount} đến hạn hôm nay**, {doneCount} việc đã xong) trên **{projects.Count} dự án**.";

			return (sb.ToString(), fallback);
		}
	}
}
