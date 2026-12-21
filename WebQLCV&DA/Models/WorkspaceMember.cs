using System.ComponentModel.DataAnnotations;

namespace WebQLCV_DA.Models
{
	public enum WorkspaceRole
	{
		Owner = 1,
		Admin = 2,
		Member = 3,
		Guest = 4
	}

	public class WorkspaceMember
	{
		[Key]
		public int Id { get; set; }

		public int WorkspaceId { get; set; }
		public Workspace? Workspace { get; set; }

		public int UserId { get; set; }
		public User? User { get; set; }

		public WorkspaceRole Role { get; set; } = WorkspaceRole.Member;

		public DateTime JoinedAt { get; set; } = DateTime.UtcNow;
	}
}