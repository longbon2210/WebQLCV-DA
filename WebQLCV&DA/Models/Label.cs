using System.ComponentModel.DataAnnotations;

namespace WebQLCV_DA.Models
{
	public class Label
	{
		[Key]
		public int Id { get; set; }

		public int ProjectId { get; set; }
		public Project? Project { get; set; }

		[Required(ErrorMessage = "Vui lòng nhập tên nhãn")]
		[MaxLength(50)]
		public string Name { get; set; } = string.Empty;

		[MaxLength(20)]
		public string Color { get; set; } = "#0d6efd";

		public ICollection<TaskLabel> TaskLabels { get; set; } = new List<TaskLabel>();
	}
}