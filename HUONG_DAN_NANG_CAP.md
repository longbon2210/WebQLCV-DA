# Tài Liệu Giải Thích Bản Nâng Cấp TaskFlow (`WebQLCV&DA`)

Tài liệu này tóm tắt toàn bộ các lỗi đã sửa, các chức năng đời sống mới được thêm vào và vị trí từng file trong mã nguồn để bạn dễ đọc hiểu, bảo trì hoặc trình bày báo cáo.

---

## 1. Các lỗi nền tảng & trải nghiệm đã khắc phục

1. **Chuẩn hóa Múi giờ Việt Nam (`GMT+7`) trên toàn hệ thống**
   - **Vấn đề cũ:** Server trên Somee chạy giờ `UTC`, dẫn đến `DateTime.Today` và `.ToLocalTime()` bị chậm 7 tiếng so với Việt Nam (từ 0h–7h sáng tính sai ngày Hôm nay/Quá hạn và lệch lịch FullCalendar).
   - **Cách giải quyết:** Viết các hàm `NowVietnam()`, `TodayVietnam()`, `ToVietnamTime()` trong `WebQLCV&DA/Helpers/TaskProjectHelper.cs` (tự nhận diện cả Windows `"SE Asia Standard Time"` lẫn Linux `"Asia/Ho_Chi_Minh"`). Toàn bộ Dashboard, Việc của tôi, Lịch Deadline, Báo cáo và Thông báo đều quy chiếu về chuẩn giờ Việt Nam.

2. **Cờ đánh dấu Cột Hoàn Thành (`IsCompletedColumn`) cho cột Kanban tùy chỉnh**
   - **Vấn đề cũ:** Hệ thống chỉ đoán cột xong theo tên (`Done` / `Hoàn thành`). Khi người dùng tạo cột thực tế như `Paid` (Đã thanh toán) hay `Đã giao hàng`, các việc trong cột đó vẫn bị báo đỏ **Quá hạn**.
   - **Cách giải quyết:** Thêm cột `IsCompletedColumn` vào `Models/BoardColumn.cs`. Khi tạo hoặc sửa cột trên Kanban (`Views/Projects/Board.cshtml`), Quản lý dự án (PM) có nút tick **"Tính việc ở cột này là Đã xong"**. `TaskProjectHelper.IsDoneColumn(BoardColumn)` ưu tiên cờ này và vẫn tương thích ngược với các cột `Done` cũ.

3. **Sửa tràn ngang Mobile (390px) & giao diện Thẻ (Card List) trên điện thoại**
   - **Vấn đề cũ:** Danh sách *"Việc cần ưu tiên xử lý"* ở Dashboard bị tràn ngang trên màn hình 390px; trang *"Việc của tôi"* dùng bảng `<table>` làm khuất cột Hạn chót.
   - **Cách giải quyết:** Thêm CSS responsive `.priority-task-item` trong `wwwroot/css/site.css` và bổ sung chế độ hiển thị **Card List riêng cho Mobile (`d-md-none`)** trong `Views/Tasks/MyTasks.cshtml`.

4. **Luồng Quên mật khẩu & Đặt lại mật khẩu bảo mật**
   - **Vấn đề cũ:** Không có chức năng Quên mật khẩu (`/Account/ForgotPassword` lỗi 404).
   - **Cách giải quyết:** Thêm `PasswordResetTokenHash` (chỉ lưu mã băm `SHA-256`, không lưu token thô vào DB, so sánh hằng số thời gian `FixedTimeEquals`, hạn 30 phút) trong `Controllers/AccountController.cs` cùng 2 trang `Views/Account/ForgotPassword.cshtml` và `Views/Account/ResetPassword.cshtml`. Hỗ trợ gửi qua SMTP Email, Telegram, và có sẵn chế độ hiển thị link thử nghiệm khi máy dev chưa cấu hình SMTP.

5. **Việt hóa 100% & hộp thoại xác nhận an toàn**
   - Việt hóa toàn bộ Enum (`Thấp / Trung bình / Cao / Khẩn cấp`, `Đang hoạt động / Tạm dừng / Đã hoàn thành / Lưu trữ`, `Chủ nhóm / Quản trị / Thành viên / Khách xem`), thông báo lỗi `DataAnnotations`, chú thích FullCalendar (`+N việc nữa`, `Cả ngày`), trang `Views/Home/Privacy.cshtml` và `Views/Shared/Error.cshtml`.
   - Thêm xác nhận `confirm()` trước khi xóa Subtask, xóa Bình luận, xóa Tệp đính kèm, xóa Thành viên; chặn Admin tự hạ quyền chính mình trong `WorkspacesController.ChangeRole`.

---

## 2. Các chức năng mới giúp Web có tính sử dụng cao trong đời sống

| Nhóm nhu cầu | Chức năng mới | File mã nguồn chính |
| :--- | :--- | :--- |
| **Ghi việc trong 3 giây** | **Nút `+ Thêm việc nhanh` ở mọi trang** (Topbar, Sidebar, nút tròn nổi góc dưới điện thoại, hoặc nhấn phím tắt `Q`). Nếu chưa chọn dự án, hệ thống tự tạo *"Cá nhân & Đời sống → Việc cá nhân hằng ngày"* để lưu ngay. | `Views/Shared/_Layout.cshtml`, `wwwroot/js/site.js`, `TasksController.QuickCapture`, `EnsurePersonalInboxProjectAsync` |
| **Cài như App điện thoại** | **Hỗ trợ PWA (Progressive Web App)**: có Web Manifest, Vector Icon và Service Worker giúp bấm *"Cài App / Thêm vào màn hình chính"* trên Android/iOS, mở toàn màn hình + nhận thông báo đẩy trình duyệt. | `wwwroot/manifest.webmanifest`, `wwwroot/sw.js`, `wwwroot/icons/icon.svg`, `Program.cs` |
| **Nhắc việc chủ động ngoài Web** | **Background Service nhắc hạn & Tóm tắt đầu ngày (Daily Digest)**: tự chạy ngầm mỗi 15 phút, nhắc việc đến hạn Hôm nay / Ngày mai và gửi bản tin tổng hợp lúc 7h00 sáng qua Chuông web + **Telegram Bot** về điện thoại. | `Services/DeadlineReminderHostedService.cs`, `Services/ExternalNotificationService.cs`, `Views/Account/Profile.cshtml` |
| **Công việc lặp lại** | **Định kỳ lặp lại (`Hàng ngày / Hàng tuần / Hàng tháng`)**: dùng cho đóng tiền điện/nhà, nhập hàng, họp tuần. Ngay khi kéo thẻ sang cột Hoàn thành, hệ thống tự động sinh kỳ tiếp theo với hạn chót mới và làm mới lại checklist. | `Models/TaskItem.cs` (`RecurrenceRule`), `TasksController.SpawnNextRecurrenceIfNeededAsync` |
| **Quản lý tiền bạc / đơn hàng** | **Chi phí Dự kiến & Chi phí Thực tế (VNĐ)** trên từng công việc; hiển thị ngay trên thẻ Kanban và tự động cộng tổng Ngân sách / Thực chi / Chênh lệch ở trang **Báo cáo dự án** + **Xuất file Excel (CSV UTF-8)**. | `Models/TaskItem.cs`, `Views/Projects/Report.cshtml`, `ProjectsController.ExportCsv` |
| **Đính kèm thực tế** | **Tải lên Hình ảnh & Tài liệu** (hóa đơn, ảnh sản phẩm, vé máy bay PDF, Word, Excel, ZIP tối đa 10 MB), có kiểm tra định dạng an toàn và xem trước ảnh thu nhỏ. | `Models/TaskAttachment.cs`, `TasksController.UploadAttachment`, `DeleteAttachment` |
| **Mẫu dự án đời sống** | **Kho 5 Mẫu dự án 1 chạm (Templates)** khi tạo dự án: *Bảng tiêu chuẩn, Kế hoạch Du lịch & Chi phí, Quản lý Đơn hàng Shop nhỏ, Đồ án Sinh viên, Việc nhà & Gia đình* (tự sinh cột, nhãn và checklist gợi ý). | `Helpers/ProjectTemplates.cs`, `Views/Projects/Create.cshtml`, `ProjectsController.Create` |
| **Cộng tác mượt mà** | **1. Offcanvas trượt ngang trên Kanban** (sửa Task ngay trên bảng không mất mạch nhìn).<br>**2. Nhắc tên `@ThànhViên`** trong bình luận bắn thông báo riêng.<br>**3. Nhật ký hoạt động (Activity Log)** ghi lại ai sửa/kéo thẻ lúc mấy giờ.<br>**4. Chia sẻ Link Công khai Chỉ-xem** (`/Projects/Shared/{token}`) cho bạn bè/khách xem không cần đăng ký tài khoản. | `Views/Projects/Board.cshtml`, `Models/TaskActivity.cs`, `Views/Projects/Shared.cshtml`, `Views/Projects/Settings.cshtml` |

---

## 3. Hướng dẫn cấu hình & triển khai lên Hosting (Somee / VPS)

1. **Cập nhật Database tự động:**
   - Mình đã tạo sẵn Migration mới trong `Migrations/*_AddLifeFeaturesAndFixes.cs` và cấu hình `db.Database.Migrate()` trong `Program.cs`. Khi bạn chạy project hoặc publish bản mới lên server, Entity Framework sẽ **tự động thêm các bảng và cột mới** vào SQL Server mà không làm mất dữ liệu cũ.
2. **Kích hoạt Bot nhắc việc Telegram (Tùy chọn, miễn phí 100%):**
   - Mở Telegram nhắn `@BotFather` gõ `/newbot` để lấy mã `TelegramBotToken`, điền vào `appsettings.json` mục `Notifications:TelegramBotToken`.
   - Người dùng vào trang **Hồ sơ & Nhắc việc** (`/Account/Profile`), điền `Chat ID` của họ (lấy từ `@userinfobot`) và bấm **Gửi tin nhắn Telegram thử nghiệm**.
3. **Kích hoạt gửi Email Quên mật khẩu thật (Tùy chọn):**
   - Điền cấu hình Gmail App Password vào mục `Smtp` trong `appsettings.json` (`Host: "smtp.gmail.com"`, `Port: 587`, `Username`, `Password`). Khi để trống, trang Quên mật khẩu sẽ tự hiển thị hộp link khôi phục chế độ thử nghiệm để bạn test ngay trên web.
