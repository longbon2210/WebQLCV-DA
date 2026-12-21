using System.ComponentModel.DataAnnotations;

namespace WebQLCV_DA.Models
{
	public class BoardColumn
	{
		[Key]
		public int Id { get; set; }

		public int ProjectId { get; set; }
		public Project? Project { get; set; }

		[Required(ErrorMessage = "Vui lòng nhập tên cột")]
		[MaxLength(80, ErrorMessage = "Tên cột tối đa 80 ký tự")]
		public string Name { get; set; } = string.Empty;

		[MaxLength(20)]
		public string Color { get; set; } = "#6c757d";

		public int Position { get; set; }

		// NOTE: Cho phép người dùng tự quy định cột tùy chỉnh (VD: "Paid", "Đã giao hàng") là cột Hoàn thành,
		// khắc phục lỗi các việc ở cột Paid bị báo đỏ "Quá hạn".
		public bool IsCompletedColumn { get; set; } = false;

		public ICollection<TaskItem> Tasks { get; set; } = new List<TaskItem>();
	}
}