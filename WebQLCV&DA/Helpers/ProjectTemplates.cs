namespace WebQLCV_DA.Helpers
{
	/// <summary>
	/// Định nghĩa 1 mẫu dự án đời sống dựng sẵn (cột Kanban + nhãn + các việc mẫu gợi ý).
	/// Giúp người dùng mới chỉ cần 1 cú click là có ngay bảng công việc thực tế thay vì màn hình trắng.
	/// </summary>
	public class ProjectTemplateDefinition
	{
		public string Key { get; init; } = string.Empty;
		public string Title { get; init; } = string.Empty;
		public string Icon { get; init; } = "bi-kanban";
		public string Subtitle { get; init; } = string.Empty;
		public List<(string Name, string Color, bool IsCompleted)> Columns { get; init; } = new();
		public List<(string Name, string Color)> Labels { get; init; } = new();
		public List<(int ColumnIndex, string Title, decimal? EstimatedCost, List<string> Subtasks)> SampleTasks { get; init; } = new();
	}

	public static class ProjectTemplates
	{
		public static readonly IReadOnlyList<ProjectTemplateDefinition> All = new List<ProjectTemplateDefinition>
		{
			new()
			{
				Key = "blank",
				Title = "Bảng Kanban tiêu chuẩn",
				Icon = "bi-columns-gap",
				Subtitle = "3 cột cơ bản: Cần làm → Đang thực hiện → Hoàn thành",
				Columns = new()
				{
					("Cần làm", "#64748b", false),
					("Đang thực hiện", "#2563eb", false),
					("Hoàn thành", "#198754", true)
				},
				Labels = new()
				{
					("Quan trọng", "#ef4444"),
					("Trao đổi", "#3b82f6")
				}
			},
			new()
			{
				Key = "travel",
				Title = "Kế hoạch Du lịch & Chi phí",
				Icon = "bi-airplane",
				Subtitle = "Chuẩn bị giấy tờ, đặt vé/khách sạn, lịch trình & tổng hợp ngân sách chuyến đi",
				Columns = new()
				{
					("Cần chuẩn bị", "#64748b", false),
					("Đang đặt dịch vụ", "#2563eb", false),
					("Đã chốt / Đã thanh toán", "#198754", true)
				},
				Labels = new()
				{
					("Di chuyển", "#0ea5e9"),
					("Lưu trú", "#8b5cf6"),
					("Ăn chơi", "#f59e0b"),
					("Giấy tờ", "#ef4444")
				},
				SampleTasks = new()
				{
					(0, "Chuẩn bị Hộ chiếu / Visa & Đổi tiền mặt", 1500000m, new() { "Kiểm tra hạn hộ chiếu > 6 tháng", "Đổi tiền mặt & cài app thanh toán", "Mua SIM / eSIM du lịch" }),
					(1, "Đặt vé máy bay / tàu xe khứ hồi", 4500000m, new() { "So sánh giá vé & giờ bay đẹp", "Lưu file PDF vé vào mục Đính kèm" }),
					(1, "Đặt khách sạn / Homestay gần trung tâm", 2800000m, new() { "Chọn phòng gần trạm tàu/bến xe", "Xác nhận giờ check-in" }),
					(0, "Lên danh sách quán ăn ngon & điểm check-in", 2000000m, new() { "Lịch trình Ngày 1", "Lịch trình Ngày 2", "Mua quà mang về" })
				}
			},
			new()
			{
				Key = "shop",
				Title = "Quản lý Đơn hàng Shop nhỏ",
				Icon = "bi-shop",
				Subtitle = "Theo dõi khách hỏi → Chốt đơn → Chuẩn bị hàng → Đang giao → Đã thu tiền",
				Columns = new()
				{
					("Khách mới hỏi", "#64748b", false),
					("Đã chốt / Đang làm", "#2563eb", false),
					("Đang giao hàng", "#d97706", false),
					("Đã giao & Thu tiền", "#198754", true)
				},
				Labels = new()
				{
					("Giao gấp", "#dc2626"),
					("Đã cọc", "#0d9488"),
					("COD", "#f59e0b"),
					("Khách quen", "#6366f1")
				},
				SampleTasks = new()
				{
					(0, "Nhập nguyên liệu / kiểm kho đầu tuần", 1200000m, new() { "Kiểm tra hàng tồn", "Chụp hóa đơn nhập hàng đính kèm vào thẻ" }),
					(1, "Đơn mẫu: Bó hoa sinh nhật giao 16h chiều", 450000m, new() { "Viết thiệp chúc mừng", "Chụp ảnh thành phẩm gửi khách duyệt", "Đặt ship giao tận nơi" })
				}
			},
			new()
			{
				Key = "student",
				Title = "Đồ án / Bài tập nhóm Sinh viên",
				Icon = "bi-mortarboard",
				Subtitle = "Phân công đề cương, code/slide, kiểm tra chéo và nộp bài đúng hạn",
				Columns = new()
				{
					("Đề cương & Phân việc", "#64748b", false),
					("Đang làm", "#2563eb", false),
					("Chờ nhóm Review", "#8b5cf6", false),
					("Đã hoàn tất", "#198754", true)
				},
				Labels = new()
				{
					("Báo cáo Word", "#2563eb"),
					("Slide thuyết trình", "#f59e0b"),
					("Code / Demo", "#10b981"),
					("Gấp", "#ef4444")
				},
				SampleTasks = new()
				{
					(0, "Chốt đề tài & phân chia phần việc cho thành viên", null, new() { "Thống nhất đề cương", "Tạo nhóm & mời các bạn bằng Mã mời" }),
					(1, "Hoàn thiện nội dung chính & sản phẩm Demo", null, new() { "Phần 1: Cơ sở lý thuyết", "Phần 2: Thực nghiệm / Demo" }),
					(0, "Làm Slide thuyết trình & tập duyệt trước ngày bảo vệ", null, new() { "Thiết kế Slide", "Đính kèm file nộp cuối cùng" })
				}
			},
			new()
			{
				Key = "family",
				Title = "Việc nhà & Chi tiêu Gia đình",
				Icon = "bi-house-heart",
				Subtitle = "Hóa đơn hàng tháng, mua sắm, sửa chữa nhà cửa & lịch gia đình",
				Columns = new()
				{
					("Việc cần làm / Cần mua", "#64748b", false),
					("Đang xử lý", "#2563eb", false),
					("Đã xong", "#198754", true)
				},
				Labels = new()
				{
					("Hóa đơn định kỳ", "#ef4444"),
					("Đi chợ / Siêu thị", "#10b981"),
					("Sửa chữa", "#f59e0b")
				},
				SampleTasks = new()
				{
					(0, "Thanh toán tiền điện, nước, Internet tháng này", 1800000m, new() { "Tiền điện", "Tiền nước", "Internet / Phí dịch vụ" }),
					(0, "Mua đồ dùng gia đình cuối tuần", 700000m, new() { "Thực phẩm tươi", "Đồ gia dụng hết" })
				}
			}
		};

		public static ProjectTemplateDefinition GetByKey(string? key)
		{
			if (string.IsNullOrWhiteSpace(key)) return All[0];
			return All.FirstOrDefault(t => t.Key.Equals(key.Trim(), StringComparison.OrdinalIgnoreCase)) ?? All[0];
		}
	}
}
