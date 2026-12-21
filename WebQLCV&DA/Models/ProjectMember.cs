using System.ComponentModel.DataAnnotations;

namespace WebQLCV_DA.Models
{
	public enum ProjectRole
	{
		PM = 1,
		Member = 2,
		Viewer = 3
	}

	public class ProjectMember
	{
		[Key]
		public int Id { get; set; }

		public int ProjectId { get; set; }
		public Project? Project { get; set; }

		public int UserId { get; set; }
		public User? User { get; set; }

		public ProjectRole Role { get; set; } = ProjectRole.Member;

		public DateTime JoinedAt { get; set; } = DateTime.UtcNow;
	}
}