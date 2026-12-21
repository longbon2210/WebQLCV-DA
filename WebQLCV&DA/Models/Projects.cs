using System.ComponentModel.DataAnnotations;

namespace WebQLCV_DA.Models
{
	public enum ProjectStatus
	{
		[Display(Name = "Đang hoạt động")]
		Active = 1,

		[Display(Name = "Tạm dừng")]
		OnHold = 2,

		[Display(Name = "Đã hoàn thành")]
		Completed = 3,

		[Display(Name = "Lưu trữ")]
		Archived = 4
	}

	public class Project
	{
		[Key]
		public int Id { get; set; }

		public int WorkspaceId { get; set; }
		public Workspace? Workspace { get; set; }

		public int CreatedById { get; set; }
		public User? CreatedBy { get; set; }

		[Required(ErrorMessage = "Vui lòng nhập tên dự án")]
		[MaxLength(150, ErrorMessage = "Tên dự án tối đa 150 ký tự")]
		public string Name { get; set; } = string.Empty;

		[MaxLength(1000, ErrorMessage = "Mô tả dự án tối đa 1000 ký tự")]
		public string? Description { get; set; }

		public ProjectStatus Status { get; set; } = ProjectStatus.Active;

		// false: mọi thành viên Workspace đều thấy | true: chỉ thành viên được mời vào Project mới thấy
		public bool IsPrivate { get; set; } = false;

		// NOTE: Mã chia sẻ link chỉ-xem (Read-only Public Link) cho khách/bạn bè không cần đăng ký tài khoản.
		// Nếu null nghĩa là đang tắt chia sẻ công khai.
		[MaxLength(40)]
		public string? PublicShareToken { get; set; }

		[DataType(DataType.Date)]
		public DateTime? StartDate { get; set; }

		[DataType(DataType.Date)]
		public DateTime? EndDate { get; set; }

		public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

		public ICollection<ProjectMember> Members { get; set; } = new List<ProjectMember>();
		public ICollection<BoardColumn> Columns { get; set; } = new List<BoardColumn>();
		public ICollection<TaskItem> Tasks { get; set; } = new List<TaskItem>();
		public ICollection<Label> Labels { get; set; } = new List<Label>();
	}
}