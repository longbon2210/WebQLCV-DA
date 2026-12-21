using Microsoft.EntityFrameworkCore;
using WebQLCV_DA.Models;

namespace WebQLCV_DA.Data
{
	public class AppDbContext : DbContext
	{
		public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
		{
		}

		public DbSet<User> Users { get; set; }
		public DbSet<Workspace> Workspaces { get; set; }
		public DbSet<WorkspaceMember> WorkspaceMembers { get; set; }
		public DbSet<Project> Projects { get; set; }
		public DbSet<ProjectMember> ProjectMembers { get; set; }
		public DbSet<BoardColumn> BoardColumns { get; set; }
		public DbSet<TaskItem> TaskItems { get; set; }
		public DbSet<Label> Labels { get; set; }
		public DbSet<TaskLabel> TaskLabels { get; set; }
		public DbSet<TaskSubtask> TaskSubtasks { get; set; }
		public DbSet<TaskComment> TaskComments { get; set; }
		public DbSet<TaskAttachment> TaskAttachments { get; set; }
		public DbSet<TaskActivity> TaskActivities { get; set; }
		public DbSet<Notification> Notifications { get; set; }
		protected override void OnModelCreating(ModelBuilder modelBuilder)
		{

			base.OnModelCreating(modelBuilder);

			modelBuilder.Entity<User>()
				.HasIndex(u => u.Email)
				.IsUnique();

			modelBuilder.Entity<Workspace>()
				.HasIndex(w => w.InviteCode)
				.IsUnique();

			modelBuilder.Entity<Workspace>()
				.HasOne(w => w.Owner)
				.WithMany()
				.HasForeignKey(w => w.OwnerId)
				.OnDelete(DeleteBehavior.Restrict);

			modelBuilder.Entity<WorkspaceMember>()
				.HasOne(wm => wm.Workspace)
				.WithMany(w => w.Members)
				.HasForeignKey(wm => wm.WorkspaceId)
				.OnDelete(DeleteBehavior.Cascade);

			modelBuilder.Entity<WorkspaceMember>()
				.HasOne(wm => wm.User)
				.WithMany()
				.HasForeignKey(wm => wm.UserId)
				.OnDelete(DeleteBehavior.Restrict);

			// Chặn 1 user tham gia trùng 2 lần vào cùng 1 Workspace
			modelBuilder.Entity<WorkspaceMember>()
				.HasIndex(wm => new { wm.WorkspaceId, wm.UserId })
				.IsUnique();
			modelBuilder.Entity<Project>()
				.HasOne(p => p.Workspace)
				.WithMany(w => w.Projects)
				.HasForeignKey(p => p.WorkspaceId)
				.OnDelete(DeleteBehavior.Cascade);

			modelBuilder.Entity<Project>()
				.HasOne(p => p.CreatedBy)
				.WithMany()
				.HasForeignKey(p => p.CreatedById)
				.OnDelete(DeleteBehavior.Restrict);

			modelBuilder.Entity<ProjectMember>()
				.HasOne(pm => pm.Project)
				.WithMany(p => p.Members)
				.HasForeignKey(pm => pm.ProjectId)
				.OnDelete(DeleteBehavior.Cascade);

			modelBuilder.Entity<ProjectMember>()
				.HasOne(pm => pm.User)
				.WithMany()
				.HasForeignKey(pm => pm.UserId)
				.OnDelete(DeleteBehavior.Restrict);

			modelBuilder.Entity<ProjectMember>()
				.HasIndex(pm => new { pm.ProjectId, pm.UserId })
				.IsUnique();

			modelBuilder.Entity<BoardColumn>()
				.HasOne(c => c.Project)
				.WithMany(p => p.Columns)
				.HasForeignKey(c => c.ProjectId)
				.OnDelete(DeleteBehavior.Cascade);

			modelBuilder.Entity<TaskItem>()
				.HasOne(t => t.Project)
				.WithMany(p => p.Tasks)
				.HasForeignKey(t => t.ProjectId)
				.OnDelete(DeleteBehavior.Cascade);

			modelBuilder.Entity<TaskItem>()
				.HasOne(t => t.Column)
				.WithMany(c => c.Tasks)
				.HasForeignKey(t => t.ColumnId)
				.OnDelete(DeleteBehavior.Restrict);

			modelBuilder.Entity<TaskItem>()
				.HasOne(t => t.CreatedBy)
				.WithMany()
				.HasForeignKey(t => t.CreatedById)
				.OnDelete(DeleteBehavior.Restrict);

			modelBuilder.Entity<TaskItem>()
				.HasOne(t => t.Assignee)
				.WithMany()
				.HasForeignKey(t => t.AssigneeId)
				.OnDelete(DeleteBehavior.Restrict);

			modelBuilder.Entity<Label>()
				.HasOne(l => l.Project)
				.WithMany(p => p.Labels)
				.HasForeignKey(l => l.ProjectId)
				.OnDelete(DeleteBehavior.Cascade);

			modelBuilder.Entity<TaskLabel>()
				.HasKey(tl => new { tl.TaskItemId, tl.LabelId });

			modelBuilder.Entity<TaskLabel>()
				.HasOne(tl => tl.TaskItem)
				.WithMany(t => t.TaskLabels)
				.HasForeignKey(tl => tl.TaskItemId)
				.OnDelete(DeleteBehavior.Cascade);

			modelBuilder.Entity<TaskLabel>()
				.HasOne(tl => tl.Label)
				.WithMany(l => l.TaskLabels)
				.HasForeignKey(tl => tl.LabelId)
				.OnDelete(DeleteBehavior.Restrict);

			// Cấu hình Subtasks: xóa Task cha thì tự động xóa toàn bộ việc con
			modelBuilder.Entity<TaskSubtask>()
				.HasOne(s => s.TaskItem)
				.WithMany(t => t.Subtasks)
				.HasForeignKey(s => s.TaskItemId)
				.OnDelete(DeleteBehavior.Cascade);

			// Cấu hình Comments: xóa Task cha -> xóa bình luận; giữ Restrict với User để tránh lỗi multiple cascade paths của SQL Server
			modelBuilder.Entity<TaskComment>()
				.HasOne(c => c.TaskItem)
				.WithMany(t => t.Comments)
				.HasForeignKey(c => c.TaskItemId)
				.OnDelete(DeleteBehavior.Cascade);

			modelBuilder.Entity<TaskComment>()
				.HasOne(c => c.User)
				.WithMany()
				.HasForeignKey(c => c.UserId)
				.OnDelete(DeleteBehavior.Restrict);

			// Cấu hình Thông báo: đánh index theo (UserId, IsRead, CreatedAt) giúp truy vấn chuông nhanh
			modelBuilder.Entity<Notification>()
				.HasOne(n => n.User)
				.WithMany()
				.HasForeignKey(n => n.UserId)
				.OnDelete(DeleteBehavior.Cascade);

			modelBuilder.Entity<Notification>()
				.HasIndex(n => new { n.UserId, n.IsRead, n.CreatedAt });

			// Cấu hình Tệp đính kèm: xóa Task cha -> xóa bản ghi đính kèm; Restrict với User để tránh multiple cascade paths
			modelBuilder.Entity<TaskAttachment>()
				.HasOne(a => a.TaskItem)
				.WithMany(t => t.Attachments)
				.HasForeignKey(a => a.TaskItemId)
				.OnDelete(DeleteBehavior.Cascade);

			modelBuilder.Entity<TaskAttachment>()
				.HasOne(a => a.UploadedBy)
				.WithMany()
				.HasForeignKey(a => a.UploadedById)
				.OnDelete(DeleteBehavior.Restrict);

			// Cấu hình Nhật ký hoạt động (Activity Log) của công việc
			modelBuilder.Entity<TaskActivity>()
				.HasOne(a => a.TaskItem)
				.WithMany(t => t.Activities)
				.HasForeignKey(a => a.TaskItemId)
				.OnDelete(DeleteBehavior.Cascade);

			modelBuilder.Entity<TaskActivity>()
				.HasOne(a => a.User)
				.WithMany()
				.HasForeignKey(a => a.UserId)
				.OnDelete(DeleteBehavior.Restrict);

			// Đánh index cho PublicShareToken của Project để tra cứu link chia sẻ công khai tức thì
			modelBuilder.Entity<Project>()
				.HasIndex(p => p.PublicShareToken);
		}
	}
}