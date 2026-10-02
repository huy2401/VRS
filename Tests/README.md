# Kiểm tra VSR

`VSR.RegressionTests` là bộ test console .NET 10, tham chiếu project ứng dụng. Mỗi ca in `PASS`; assertion thất bại ném exception và tiến trình trả mã lỗi khác 0. Chạy từ `D:/VSR`:

```powershell
dotnet run --project VSR/Tests/VSR.RegressionTests/VSR.RegressionTests.csproj -p:UseAppHost=false -p:BaseOutputPath=D:/VSR/buildcheck-editing/
```

Đầu ra riêng tránh ghi đè ứng dụng đang mở. Bộ test dùng Windows DPAPI nên cần chạy trên Windows. Không gọi IOC thật; HTTP/TLS dùng loopback, thông báo dùng dịch vụ giả, tài khoản dùng dữ liệu giả, Excel và ZIP dùng thư mục tạm được dọn sau test.

| Nhóm | Nội dung |
| --- | --- |
| Program.cs | Khôi phục chỉ tiêu mới sau cấp ID, khóa trùng, chiều cao dòng |
| ReviewFixTests.cs | Chuỗi/số, kết quả lưu, lỗi HTTP, DPAPI, thông báo, cache, cookie/TLS, chọn hàng loạt |
| CleanupTests.cs | Toast, clipboard, Undo/Redo khi dán, xuất XLSX và ZIP |
| ArchitectureTests.cs | Công thức, kỳ dữ liệu, lọc/nhóm/chọn báo cáo, lịch sử chỉnh sửa, tab, nhập/so sánh Excel |
| OrganizationServiceTests.cs | RestService dùng phiên hiện tại, phạm vi biểu mẫu/kỳ/đơn vị, kết quả rỗng, lỗi HTTP/JSON, dữ liệu đầu vào thiếu |
| NotificationRetentionTests.cs | Khoảng hai năm, dọn thông báo đã đọc quá một năm, ranh giới ngày/năm nhuận, lỗi/đổi phiên, tham số API danh sách và badge |
| SaveMergeTests.cs | Hợp nhất dữ liệu mới, giữ sửa đổi cục bộ, loại xung đột giá trị trùng, giữ trạng thái chờ chọn và hai cách giải quyết |
| GridUiTests.cs | Khởi tạo XAML, dựng cột, con trỏ của bốn cột cố định khi rê chuột/vào sửa/rời ô/tái sử dụng dòng bằng Avalonia.Headless |

Các ca kiểm tra công thức, khóa, lọc, chọn và lịch sử là unit test. Các ca file, transport, DPAPI và headless là kiểm tra tích hợp cục bộ. Hiện có 43 ca, gồm hợp nhất dữ liệu/xung đột, cột mã chỉ tiêu cha và vị trí/STT khi thêm dòng con. Đây không phải project dùng test adapter: `dotnet test` không chạy các assertion này.

Khi bổ sung test, đặt vào nhóm chức năng tương ứng và gọi trong `RunAsync`. Tạo dữ liệu tối thiểu thể hiện hành vi cần bảo vệ; tránh phụ thuộc thứ tự ca, tài khoản thật hoặc nội dung báo cáo thực. Dùng `InternalsVisibleTo` đã khai báo trong ứng dụng khi cần kiểm tra helper nội bộ, không mở API public chỉ để test.
