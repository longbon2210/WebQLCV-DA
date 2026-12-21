using System.ComponentModel.DataAnnotations;

namespace WebQLCV_DA.Models
{
	public class Workspace
	{
		[Key]
		public int Id { get; set; }

		[Required(ErrorMessage = "Vui lòng nhập tên Workspace")]
		[MaxLength(100, ErrorMessage = "Tên Workspace tối đa 100 ký tự")]
		public string Name { get; set; } = string.Empty;

		[MaxLength(500, ErrorMessage = "Mô tả tối đa 500 ký tự")]
		public string? Description { get; set; }

		// NOTE: Đánh dấu không gian cá nhân tự động tạo cho tính năng "+ Thêm việc nhanh" (Hộp thư cá nhân)
		public bool IsPersonal { get; set; } = false;

		// Mã mời ngắn gọn để chia sẻ link tham gia nhóm không cần gửi email
		[Required]
		[MaxLength(20)]
		public string InviteCode { get; set; } = Guid.NewGuid().ToString("N")[..8].ToUpper();

		public int OwnerId { get; set; }
		public User? Owner { get; set; }

		public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

		public ICollection<WorkspaceMember> Members { get; set; } = new List<WorkspaceMember>();
		public ICollection<Project> Projects { get; set; } = new List<Project>();
	}
}