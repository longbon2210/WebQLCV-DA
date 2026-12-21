using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using WebQLCV_DA.Data;
using WebQLCV_DA.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews();
builder.Services.AddHttpClient();

// NOTE: Đăng ký dịch vụ gửi Telegram/Email và dịch vụ chạy ngầm quét nhắc hạn & tóm tắt việc đầu ngày
builder.Services.AddScoped<ExternalNotificationService>();
builder.Services.AddHostedService<DeadlineReminderHostedService>();

builder.Services.AddDbContext<AppDbContext>(options =>
	options.UseSqlServer(
		builder.Configuration.GetConnectionString("DefaultConnection"),
		sql =>
		{
			// NOTE: Tự thử kết nối lại khi SQL Server trên Somee chập chờn và tăng CommandTimeout
			sql.EnableRetryOnFailure(maxRetryCount: 3, maxRetryDelay: TimeSpan.FromSeconds(5), errorNumbersToAdd: null);
			sql.CommandTimeout(45);
		}));

// Thêm xác thực bằng Cookie
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
	.AddCookie(options =>
	{
		options.LoginPath = "/Account/Login";
		options.LogoutPath = "/Account/Logout";
		options.ExpireTimeSpan = TimeSpan.FromDays(7);
	});

var app = builder.Build();

// NOTE: Tự động áp dụng EF Core Migration mới nhất khi khởi động web (giúp deploy lên Somee/VPS tự cập nhật bảng mới an toàn)
using (var scope = app.Services.CreateScope())
{
	var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
	try
	{
		var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
		db.Database.Migrate();
	}
	catch (Exception ex)
	{
		logger.LogWarning(ex, "Không thể tự động chạy Migrate lúc khởi động.");
	}
}

if (app.Environment.IsDevelopment())
{
	WebQLCV_DA.Helpers.TaskProjectHelper.RunDevelopmentSelfChecks();
}
else
{
	app.UseExceptionHandler("/Home/Error");
	app.UseHsts();
}

app.UseHttpsRedirection();

// NOTE: Hỗ trợ phục vụ file .webmanifest chuẩn MIME cho cài đặt PWA lên điện thoại
var contentTypeProvider = new Microsoft.AspNetCore.StaticFiles.FileExtensionContentTypeProvider();
contentTypeProvider.Mappings[".webmanifest"] = "application/manifest+json";
app.UseStaticFiles(new StaticFileOptions { ContentTypeProvider = contentTypeProvider });

app.UseStatusCodePagesWithReExecute("/Home/StatusCode", "?code={0}");

app.UseRouting();

app.UseAuthentication(); // BẮT BUỘC đặt trước UseAuthorization
app.UseAuthorization();

app.MapControllerRoute(
	name: "default",
	pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();