# TÀI LIỆU KỸ THUẬT & HƯỚNG DẪN DỰ ÁN VSR (CLIENT APP - .NET 10 / AVALONIA UI)

> **Tên dự án**: VSR - Phần Mềm Quản Lý & Nhập Liệu Báo Cáo IOC Hà Tĩnh (Client Edition)  
> **Tệp cấu hình Project**: [`VSR.csproj`](file:///d:/VSR/VSR/VSR/VSR.csproj)  
> **Đường dẫn thư mục**: `d:\VSR\VSR\VSR\`  
> **Nền tảng công nghệ**: C# 13, .NET 10.0 (`net10.0`), Avalonia UI 12.1.0, MVVM Pattern, ClosedXML, SkiaSharp
> **Mục tiêu**: Ứng dụng Desktop dành riêng cho các Sở, Ban, Ngành, Đơn vị trực thuộc tỉnh Hà Tĩnh tra cứu, nhập liệu chỉ tiêu, nộp báo cáo, trình lãnh đạo, theo dõi trạng thái, duyệt báo cáo/đính chính và tổng hợp số liệu trực tiếp qua hệ thống Trung tâm Điều hành Thông minh (**IOC Hà Tĩnh** - `https://baocao.hatinh.gov.vn/ioc/RestService`).

---

## 1. Tổng Quan Dự Án & Kiến Trúc Hệ Thống

Ứng dụng **VSR Client** đóng vai trò là giao diện máy trạm (Desktop Client) kết nối trực tiếp với cổng dịch vụ RESTful của hệ thống IOC Hà Tĩnh. Ứng dụng cung cấp trải nghiệm nhập liệu chuyên nghiệp, hỗ trợ đầy đủ các thao tác bảng tính tương tự Microsoft Excel và xử lý đồng bộ dữ liệu thời gian thực.

```mermaid
graph TD
    subgraph "Hệ Thống IOC Hà Tĩnh (Server)"
        IOC["https://baocao.hatinh.gov.vn/ioc/RestService"]
        AUTH_SERV["login.ValidateUser & manager.jsp"]
        SMS_SERV["/sendSms"]
    end

    subgraph "Ứng Dụng VSR Client (.NET 10 / Avalonia UI)"
        UI_MAIN["MainWindow.axaml\n(5 Tab nghiệp vụ + Bộ lọc đa chiều + DataGrid)"]
        UI_EDIT["ReportEditWindow.axaml\n(Bảng nhập liệu / Tổng hợp chỉ tiêu)"]
        UI_DIALOGS["Hộp thoại chức năng\n(CheckAssignedUnits, SubmitToLeader, RejectReport, v.v.)"]

        VM_MAIN["MainViewModel\n(ReportList, NotificationCenter, Navigation)"]
        VM_EDIT["ReportEditViewModel\n(Undo/Redo, Snapshot, Layout)"]
        VM_LOGIN["LoginViewModel\n(Quản lý tài khoản & Tự động đăng nhập)"]

        subgraph "Tầng Dịch Vụ Nghiệp Vụ (Services)"
            SVC_AUTH["AuthService & CredentialFileCodec\n(Xác thực & Mã hóa DPAPI)"]
            SVC_CATALOG["ReportCatalogService\n(Tải danh sách 5 Tab)"]
            SVC_SCHEMA["ReportSchemaService\n(Cấu hình cột động)"]
            SVC_IND_R["IndicatorReadService\n(Đọc chỉ tiêu & kỳ trước)"]
            SVC_IND_W["IndicatorWriteService\n(Lưu & Xóa chỉ tiêu)"]
            SVC_WORKFLOW["ReportWorkflowService\n(Trình, Gửi, Duyệt, Từ chối, Đính chính)"]
            SVC_AGG["ReportAggregationService\n(Tổng hợp số liệu đa đơn vị)"]
            SVC_ORG["ReportOrganizationService\n(Kiểm tra đơn vị nộp báo cáo)"]
            SVC_NOTIF["NotificationService\n(ADM023 Notification Center)"]
            SVC_EXCEL["ReportExcelExporter, Importer, Comparer, Archive\n(Xử lý Excel & ZIP)"]
            SVC_CLIPBOARD["ReportClipboard\n(Sao chép / Dán TSV chuẩn Excel)"]
            SVC_UPDATE["UpdateService\n(Cập nhật ứng dụng tự động)"]
        end

        subgraph "Tầng Mạng & Kết Nối"
            HTTP["IocHttp\n(SocketsHttpHandler Connection Pool)"]
            RESP["IocResponse & IocSaveResponse\n(Phân tích JSON & Bắt lỗi hết phiên)"]
        end

        UI_MAIN <--> VM_MAIN
        UI_EDIT <--> VM_EDIT
        UI_DIALOGS <--> VM_MAIN
        UI_DIALOGS <--> VM_EDIT

        VM_MAIN --> SVC_CATALOG
        VM_MAIN --> SVC_WORKFLOW
        VM_MAIN --> SVC_NOTIF
        VM_EDIT --> SVC_IND_R
        VM_EDIT --> SVC_IND_W
        VM_EDIT --> SVC_AGG
        VM_EDIT --> SVC_ORG
        VM_EDIT --> SVC_EXCEL
        VM_LOGIN --> SVC_AUTH
        
        SVC_CATALOG --> HTTP
        SVC_IND_R --> HTTP
        SVC_IND_W --> HTTP
        SVC_WORKFLOW --> HTTP
        SVC_AGG --> HTTP
        SVC_ORG --> HTTP
        SVC_NOTIF --> HTTP
        
        HTTP <--> IOC
        SVC_AUTH <--> AUTH_SERV
        SVC_WORKFLOW -.-> SMS_SERV
    end
```

---

## 2. Cấu Trúc Thư Mục & Thành Phần Codebase

Toàn bộ mã nguồn được tổ chức theo kiến trúc phân tách trách nhiệm rõ ràng (Separation of Concerns), loại bỏ mã dư thừa và các phụ thuộc không còn sử dụng:

```
d:\VSR\VSR\
├── VSR/
│   ├── VSR.csproj                      # Cấu hình project .NET 10, nullable, build output
│   ├── App.axaml / App.axaml.cs        # Nạp Fluent Theme, DataGrid Fluent Style, khởi chạy ứng dụng
│   ├── MainWindow.axaml / .cs          # Cửa sổ chính: 5 Tab Sidebar, bộ lọc đa chiều, danh sách báo cáo
│   ├── Program.cs                      # Điểm khởi chạy (Main Entry Point)
│   ├── app.manifest                    # Manifest cấu hình DPI-awareness & Windows Compatibility
│   ├── config.json                     # Danh mục mã báo cáo, đơn vị, chu kỳ tham chiếu
│   ├── ioc_fields_config.json          # Ánh xạ tên trường dữ liệu động IOC
│   ├── payloads_restservice.json       # Tài liệu tham khảo cấu trúc request RestService
│   │
│   ├── Models/                         # Đối tượng dữ liệu (Data Transfer Objects & Entities)
│   │   ├── AccountCredential.cs        # Thông tin tài khoản lưu trữ (Username, DPAPI ProtectedPassword, UnitName)
│   │   ├── AssignedUnitStatus.cs       # Trạng thái nộp báo cáo của đơn vị cấp dưới (FNC006_S200)
│   │   ├── AuthSession.cs              # Thông tin phiên đăng nhập (CookieString, UUID, UserID, OrgID, TenantID)
│   │   ├── ColumnHeaderInfo.cs         # Cấu hình cột số liệu động (FldCode, HeaderName, ColumnWidth, IsString)
│   │   ├── IndicatorItem.cs            # Dòng chỉ tiêu trong bảng (STT, Mã, Tên, ĐVT, Cột động, Màu so sánh)
│   │   ├── NotificationItem.cs         # Dữ liệu thông báo hệ thống ADM023
│   │   ├── ReportItem.cs               # Báo cáo (Mã, Tên, Kỳ, Đơn vị, Trạng thái, DateSortKey, Badge)
│   │   └── RestServicePayload.cs       # Cấu trúc JSON Request chuẩn gửi tới /ioc/RestService
│   │
│   ├── Services/                       # Tầng dịch vụ nghiệp vụ độc lập (Business Services)
│   │   ├── AuthService.cs              # Đăng nhập, giải mã Captcha RealPerson, nạp danh sách tài khoản
│   │   ├── CredentialFileCodec.cs      # Mã hóa/giải mã mật khẩu tài khoản qua Windows DPAPI (CurrentUser)
│   │   ├── IocHttp.cs                  # Quản lý HttpClient dùng chung connection pool SocketsHttpHandler
│   │   ├── IocResponse.cs              # Phân tích phản hồi RestService, chuẩn hóa ID, nhận diện hết phiên
│   │   ├── NotificationService.cs      # Thực thi các API thông báo ADM023 và gửi thông báo tương tác SMS
│   │   ├── NotificationReadCache.cs    # Bộ nhớ đệm danh sách thông báo đã đọc (chia sẻ request, cache 1 phút)
│   │   ├── ReportCatalogService.cs     # Tải danh sách báo cáo cho 5 phân hệ (FNC002, FNC010)
│   │   ├── ReportSchemaService.cs      # Đọc cấu hình cột động và độ rộng cột (FNC003_S13, S315/S312)
│   │   ├── IndicatorReadService.cs     # Đọc cấu trúc biểu mẫu, công thức và dữ liệu chỉ tiêu (FNC003_P03/P105/S202)
│   │   ├── IndicatorWriteService.cs    # Lưu số liệu (FNC003_P220), xóa chỉ tiêu (FNC003_P09), kiểm tra xung đột
│   │   ├── ReportWorkflowService.cs    # Trình lãnh đạo, gửi báo cáo, duyệt, từ chối, yêu cầu đính chính
│   │   ├── ReportAggregationService.cs # Quét số liệu từ các đơn vị và tổng hợp vào biểu mẫu
│   │   ├── ReportOrganizationService.cs# Kiểm tra tiến độ nộp báo cáo của đơn vị cấp dưới qua FNC006_S200
│   │   ├── IndicatorFormulaEngine.cs   # Tính toán công thức SUM/AVG/MAX/MIN và biểu thức FORMULA động
│   │   ├── ReportMetadata.cs           # Xử lý chu kỳ (SubmitType, PreTimeId, PeriodSortKey)
│   │   ├── ReportExcelImporter.cs      # Nhập dữ liệu từ Excel theo mã, tên chỉ tiêu hoặc vị trí
│   │   ├── ReportExcelComparer.cs      # Đọc và đối soát dữ liệu báo cáo với file Excel theo tiêu chí
│   │   ├── ReportExcelExporter.cs      # Xuất bảng báo cáo ra định dạng XLSX (ClosedXML) kèm cột Mã chỉ tiêu cha
│   │   ├── ReportArchiveExporter.cs    # Đóng gói hàng loạt báo cáo thành file ZIP qua file tạm an toàn
│   │   ├── ReportClipboard.cs          # Chuyển đổi dữ liệu ô sang TSV và lập danh sách thay đổi khi dán
│   │   └── UpdateService.cs            # Kiểm tra phiên bản mới và tự động cập nhật phần mềm
│   │
│   ├── ViewModels/                     # Tầng điều khiển giao diện (MVVM Pattern)
│   │   ├── ViewModelBase.cs            # Lớp cơ sở INotifyPropertyChanged & SetProperty
│   │   ├── LoginViewModel.cs           # Quản lý form đăng nhập, gợi ý danh sách tài khoản
│   │   ├── MainViewModel.cs            # Điều phối phiên đăng nhập, nạp tab, tìm kiếm và lọc đa chiều
│   │   ├── ReportListViewModel.cs      # Quản lý danh sách báo cáo, mở rộng/thu gọn nhóm, chọn checkbox
│   │   ├── NotificationCenterViewModel.cs # Quản lý tải thông báo, bộ lọc Chưa đọc/Đã đọc, huy hiệu badge
│   │   ├── ReportNavigationViewModel.cs# Quản lý trạng thái hiển thị màu sắc, font chữ và tiêu đề của 5 Tab
│   │   └── ReportEditViewModel.cs      # Quản lý dữ liệu bảng chỉ tiêu, Undo/Redo, bộ đếm ký tự, lưu số liệu
│   │
│   ├── Views/                          # Giao diện người dùng & Bộ điều khiển tương tác (Views & Controllers)
│   │   ├── MainWindow.axaml / .cs      # Cửa sổ chính của ứng dụng
│   │   ├── ReportEditWindow.axaml / .cs# Cửa sổ nhập liệu / tổng hợp số liệu
│   │   ├── SingleReportActions.cs      # Điều phối các thao tác trên từng báo cáo đơn lẻ
│   │   ├── BatchReportActions.cs       # Điều phối các thao tác xử lý hàng loạt trên nhiều báo cáo
│   │   ├── ReportGridColumnBuilder.cs  # Khởi tạo cột động, ô nhập liệu, xử lý LostFocus, Format số/chuỗi
│   │   ├── ReportGridInteraction.cs    # Quản lý focus, chọn vùng ô, điều hướng phím, cuộn chuột tự động
│   │   ├── ReportGridCursors.cs        # Định nghĩa con trỏ chuột chữ thập (chọn ô) và chữ I (nhập liệu)
│   │   ├── ReportCellCursorBehavior.cs # Đồng bộ con trỏ chuột cho 4 cột cố định và các cột động
│   │   ├── ApproveCorrectionDialog.axaml/.cs  # Hộp thoại duyệt nhiều yêu cầu đính chính
│   │   ├── CheckAssignedUnitsDialog.axaml/.cs # Hộp thoại kiểm tra tiến độ nộp báo cáo của các đơn vị
│   │   ├── ConfirmDeleteAccountDialog.axaml/.cs # Hộp thoại xác nhận xóa tài khoản đã lưu
│   │   ├── ExcelCompareConfigDialog.axaml/.cs # Hộp thoại cấu hình tiêu chí so sánh Excel
│   │   ├── RejectReportDialog.axaml/.cs       # Hộp thoại nhập lý do từ chối báo cáo
│   │   ├── RejectionReasonDialog.axaml/.cs    # Hộp thoại xem lý do từ chối / thông báo chi tiết
│   │   ├── RequiredUpdateDialog.cs            # Hộp thoại thông báo bắt buộc cập nhật ứng dụng
│   │   └── SubmitToLeaderDialog.axaml/.cs     # Hộp thoại nhập ý kiến trình lãnh đạo
│   │
│   └── Helpers/                        # Các lớp tiện ích hỗ trợ (Utilities & Codecs)
│       ├── EditHistory.cs              # Quản lý lịch sử Undo / Redo cho bảng nhập liệu
│       ├── IndicatorRowLayout.cs       # Ước lượng chiều cao dòng tự động cho cột chuỗi và cột số
│       ├── IndicatorSaveMerge.cs       # Hợp nhất dữ liệu mới từ máy chủ và phát hiện xung đột khi lưu
│       ├── IndicatorSnapshotIndex.cs   # Lưu trữ và đối chiếu snapshot giá trị chỉ tiêu cũ/mới an toàn
│       ├── IocConstants.cs             # Định nghĩa hằng số Stored Procedure, Fcode, Tên trường IOC
│       ├── IocSaveResponse.cs          # Kiểm tra tính hợp lệ của phản hồi lưu số liệu (MSG_CODE = 1)
│       ├── LatestRequest.cs            # Quản lý phiên truy vấn để hủy bỏ các kết quả cũ đến sau
│       ├── NotificationIdentity.cs     # Chuẩn hóa khóa định danh và lọc các thông báo cũ trùng lặp
│       ├── NotificationReportMatcher.cs# Đối chiếu thông báo hệ thống với báo cáo tương ứng
│       ├── NotificationRetention.cs    # Quy tắc giới hạn lịch sử 2 năm và điều kiện xóa thông báo cũ > 1 năm
│       ├── ReportListBuilder.cs        # Lọc, phân loại, sắp xếp và tạo cấu trúc nhóm phân cấp cho DataGrid
│       ├── ReportValueCodec.cs         # Chuẩn hóa và bảo toàn giá trị cột chuỗi / cột số khi đọc và lưu
│       ├── ToastLifetime.cs            # Quản lý vòng đời thông báo góc màn hình, tự động hủy lượt cũ
│       └── VietnameseNumberHelper.cs   # Định dạng số thực tiếng Việt, chuẩn hóa thập phân, kiểm tra đầu vào
│
└── Tests/
    └── VSR.RegressionTests/            # Dự án kiểm tra hồi quy độc lập (44 Automated Tests)
        ├── VSR.RegressionTests.csproj  # Cấu hình project test Console tích hợp Avalonia.Headless
        ├── Program.cs                  # Bộ điều khiển chạy test, kiểm tra STT dòng mới và tổng hợp kết quả
        ├── ReviewFixTests.cs           # Kiểm tra cột chuỗi, IocSaveResponse, DPAPI, HTTP Pool, Cookies
        ├── CleanupTests.cs             # Kiểm tra ToastLifetime, Clipboard TSV, Phím Delete vùng ô, Excel Exporter, Lưu ZIP an toàn
        ├── ArchitectureTests.cs        # Kiểm tra công thức SUM/AVG/MAX/MIN, Chu kỳ, Lọc danh mục, Undo/Redo
        ├── OrganizationServiceTests.cs # Kiểm tra dịch vụ tra cứu đơn vị FNC006_S200 qua máy chủ Loopback
        ├── NotificationRetentionTests.cs # Kiểm tra ranh giới thời gian 2 năm, điều kiện dọn dẹp và phân trang
        ├── SaveMergeTests.cs           # Kiểm tra hợp nhất dữ liệu máy chủ, bảo toàn ô sửa và giải quyết xung đột
        └── GridUiTests.cs              # Kiểm tra giao diện XAML Headless, dựng cột và con trỏ chuột
```

---

## 3. Kiến Trúc 5 Phân Hệ Nghiệp Vụ Tại Cửa Sổ Chính (`MainWindow`)

Thanh điều hướng bên trái (Sidebar Navigation) phân loại danh sách báo cáo theo 5 phân hệ tương ứng với vòng đời nghiệp vụ:

```mermaid
graph LR
    Tab1["1. ✏️ Nhập báo cáo số liệu\n(State 1, 5, 6, 7)"] --> Tab2["2. 🚀 Gửi báo cáo\n(State 2, 3, 4)"]
    Tab2 --> Tab3["3. 📊 Theo dõi trạng thái\n(State 3, 4)"]
    Tab2 --> Tab4["4. 🛡️ Duyệt báo cáo\n(State 3, 4)"]
    Tab5["5. ⚡ Tổng hợp báo cáo\n(Báo cáo tổng hợp)"]
```

### 3.1. Phân Hệ 1: ✏️ Nhập Báo Cáo Số Liệu (`SelectedNavIndex = 0`)
- **Nguồn dữ liệu**: Thủ tục `FNC002_S107_1` qua [`ReportCatalogService`](file:///d:/VSR/VSR/VSR/Services/ReportCatalogService.cs).
- **Trạng thái hiển thị**: `Đang nhập liệu`, `Đã giao` (Status 1), `Bị từ chối / Trả lại` (Status 5), `Yêu cầu đính chính` (Status 6, 7).
- **Thao tác**: Nhấn icon cây bút ✏️ để mở [`ReportEditWindow`](file:///d:/VSR/VSR/VSR/Views/ReportEditWindow.axaml.cs) ở chế độ Nhập liệu. Hỗ trợ nút **Trình lãnh đạo hàng loạt**.

### 3.2. Phân Hệ 2: 🚀 Gửi Báo Cáo (`SelectedNavIndex = 1`)
- **Nguồn dữ liệu**: Thủ tục `FNC010_S22_2`.
- **Trạng thái hiển thị**: `Đã trình lãnh đạo` (Status 2), `Lãnh đạo đã duyệt` / `Đã gửi cấp trên` (Status 3), `Đã phê duyệt` (Status 4).
- **Thao tác hàng loạt**:
  - ✈️ **Gửi nhiều báo cáo**: Gửi danh sách các báo cáo đã chọn lên IOC Tỉnh (`FNC010_P19`, State = 3).
  - 🚫 **Từ chối nhiều báo cáo**: Trả lại các báo cáo đã trình lãnh đạo về trạng thái nhập liệu (`FNC010_P19`, State = 1).

### 3.3. Phân Hệ 3: 📊 Theo Dõi Trạng Thái Báo Cáo (`SelectedNavIndex = 2`)
- **Nguồn dữ liệu**: Thủ tục `FNC010_S24`.
- **Trạng thái hiển thị**: `Báo cáo đã được gửi` (Status 3), `Báo cáo đã được duyệt` (Status 4), và `Báo cáo đã hết hạn` (các báo cáo đã quá hạn nộp nhưng chưa được duyệt).
- **Đặc điểm giao diện**: Cột đầu tiên sử dụng Checkbox thay thế cho cột STT, hỗ trợ chọn từng báo cáo hoặc cả nhóm để **Xuất Excel hàng loạt** vào tệp ZIP.
- 🔄 **Yêu cầu đính chính hàng loạt**: Cho phép tích chọn nhiều báo cáo đủ điều kiện rồi gửi yêu cầu đính chính. Các traffic RestService đã lưu ngày 25/09/2026 không có request `FNC002_P07` hoặc `FNC010_P23` dùng danh sách nhiều `INPUT_GRANT_ID`, nên chưa có bằng chứng về API đính chính hàng loạt thực sự trên web IOC. VSR dùng luồng đơn đang hoạt động `FNC010_P23` (`State = 6`) và fan-out tối đa **4 request đồng thời**; báo cáo không đủ điều kiện được bỏ qua, lỗi được tổng hợp theo từng báo cáo và danh sách được tải lại nếu có ít nhất một yêu cầu thành công.

### 3.4. Phân Hệ 4: 🛡️ Duyệt Báo Cáo (`SelectedNavIndex = 3`)
- **Nguồn dữ liệu**: Thủ tục `FNC010_S20`.
- **Trạng thái hiển thị**: `Báo cáo đã gửi` (Status 3), `Yêu cầu đính chính` (Status 3/4 có cờ đính chính), `Báo cáo đã được duyệt` (Status 4).
- **Thao tác hàng loạt**:
  - 📝 **Duyệt đính chính (`ApproveCorrectionDialog`)**: Đồng ý mở quyền sửa (`FNC010_P23`, State = 6) hoặc giữ nguyên trạng thái duyệt (`State = 4`).
  - 🚫 **Từ chối duyệt (`RejectReportDialog`)**: Gửi lý do từ chối lên IOC (`FNC010_P19`, State = 8).
  - ✅ **Duyệt nhiều báo cáo**: Phê duyệt hàng loạt các báo cáo ở trạng thái "Đã gửi" (`FNC010_P19`, State = 4). Tự động thông báo nếu danh sách chọn không có báo cáo nào ở trạng thái chờ duyệt.

### 3.5. Phân Hệ 5: ⚡ Tổng Hợp Báo Cáo (`SelectedNavIndex = 4`)
- **Nguồn dữ liệu**: Thủ tục `FNC002_S08`.
- **Thao tác hàng loạt**:
  - ⚡ **Tổng hợp đã duyệt**: Tự động lấy số liệu từ các đơn vị cấp dưới đã được duyệt (`Status == 4`) qua [`ReportAggregationService`](file:///d:/VSR/VSR/VSR/Services/ReportAggregationService.cs).
  - ⚡ **Tổng hợp tất cả**: Lấy số liệu từ tất cả các đơn vị đã nộp số liệu (loại trừ `Status == 1 - Đã giao`).
  - 👔 **Trình báo cáo (Hàng loạt)**: Trình lãnh đạo danh sách biểu mẫu tổng hợp (`FNC010_P19`, State = 2).

---

## 4. Bảng Mã Trạng Thái & Màu Sắc Badge Giao Diện

| Mã Status | Tên trạng thái | Phân hệ chính | Nền Badge | Viền Badge | Chữ Badge |
| :---: | :--- | :---: | :---: | :---: | :---: |
| **`1`** | **Đã giao** | ✏️ Nhập báo cáo | `#E0F2FE` | `#BAE6FD` | `#0369A1` |
| **`1` (nhập)** | **Đang nhập liệu, tổng hợp** | ✏️ Nhập báo cáo | `#EEF2FF` | `#C7D2FE` | `#4338CA` |
| **`5`, `8`, `9`** | **Bị từ chối / Trả lại** | ✏️ Nhập báo cáo | `#FEE2E2` | `#FECACA` | `#DC2626` |
| **`6`, `7`** | **Yêu cầu đính chính** | ✏️ Nhập báo cáo | `#FEE2E2` | `#FECACA` | `#DC2626` |
| **`2`** | **Đã trình lãnh đạo** | 🚀 Gửi báo cáo | `#EFF6FF` | `#BFDBFE` | `#1E40AF` |
| **`3`** | **Báo cáo đã gửi** | 🚀 Gửi / 📊 Theo dõi | `#FEF3C7` | `#FDE68A` | `#B45309` |
| **`4`** | **Báo cáo đã được duyệt** | 📊 Theo dõi / 🛡️ Duyệt | `#DCFCE7` | `#86EFAC` | `#15803D` |
| **Hết hạn** | **Báo cáo đã hết hạn** | Toàn bộ các phân hệ | `#FEE2E2` | `#FECACA` | `#DC2626` |

---

## 5. Màn Hình Nhập Liệu & Chỉnh Sửa Báo Cáo (`ReportEditWindow`)

Cửa sổ [`ReportEditWindow`](file:///d:/VSR/VSR/VSR/Views/ReportEditWindow.axaml.cs) cung cấp trải nghiệm bảng tính chuyên sâu tương tự Excel:

### 5.1. Bảng So Sánh Chức Năng Thanh Công Cụ

| Nút chức năng | Chế độ Nhập liệu | Chế độ Tổng hợp | Mô tả hành vi |
| :--- | :---: | :---: | :--- |
| ⚡ **Tổng hợp báo cáo đã duyệt** | Ẩn | **Hiện** | Quét & tổng hợp từ các đơn vị có `Status == 4` qua `FNC006_S200` + `FNC003_P105`. |
| ⚡ **Tổng hợp tất cả báo cáo** | Ẩn | **Hiện** | Quét & tổng hợp từ tất cả đơn vị đã thao tác (`Status != 1`). |
| 🏢 **Kiểm tra đơn vị gửi báo cáo** | Ẩn | **Hiện** | Hiển thị danh sách các đơn vị cấp dưới được giao và tiến độ nộp báo cáo. |
| 📥 **Lấy dữ liệu kỳ trước** | **Hiện** | Ẩn | Lấy số liệu kỳ trước (`pre_time_id`) nạp vào bảng dữ liệu hiện tại. |
| 📂 **Nhập Excel** | **Hiện** | Ẩn | Nạp số liệu từ tệp Excel vào bảng theo mã chỉ tiêu, tên chỉ tiêu hoặc thứ tự. |
| 🔎 **So sánh Excel** | **Hiện** | **Hiện** | Đối soát dữ liệu với file Excel chỉ đọc; các ô sai khác được tô nền `#FEE2E2` và viền đỏ. |
| 📤 **Xuất Excel** | **Hiện** | **Hiện** | Xuất dữ liệu bảng ra file XLSX (ClosedXML) kèm cột *Mã chỉ tiêu cha*. |
| 💾 **Lưu số liệu** | **Hiện** | Ẩn | Gửi số liệu cập nhật lên IOC qua `FNC003_P220`. Kiểm tra xung đột trước khi lưu. |
| 🚀 **Trình lãnh đạo** | **Hiện** | **Hiện** | Tự động lưu số liệu mới nhất và gửi lệnh trình lãnh đạo (`FNC010_P23`, State = 2). |

### 5.2. Các Quy Tắc Tương Tác Giống Excel

1. **Tương tác ô dữ liệu**:
   - **Nhấp chuột đơn (Single-click)**: Ô được chọn sẽ hiển thị viền xanh đậm rõ nét (`#2563EB`, dày 1px), **không kích hoạt highlight toàn bộ dòng**.
   - **Nhấp đúp chuột (Double-click)**: Chuyển ô sang chế độ chỉnh sửa (`Edit Mode`), đặt con trỏ nháy chữ I tại đúng vị trí nhấp chuột của người dùng thay vì bôi đen toàn bộ nội dung.
   - **Bôi đen văn bản**: Chỉ thực hiện bôi đen khi người dùng nhấn chuột 2 lần rồi kéo, hoặc nhấn tổ hợp phím **Ctrl+A**.
   - **Điều hướng phím mũi tên**: Khi đang sửa nội dung trong ô, phím mũi tên trái/phải di chuyển con trỏ chữ I bên trong chuỗi văn bản; không nhảy sang ô khác trừ khi ô trống hoặc người dùng nhấn Enter/Tab để xác nhận giá trị.

2. **Đồng nhất con trỏ chuột (`ReportCellCursorBehavior`)**:
   - Khi rê chuột trên ô hoặc chọn ô (ở cả 4 cột cố định: STT, Mã, Tên, Đơn vị tính và các cột dữ liệu động): Con trỏ chuột là **chữ thập trắng viền đen** (kích thước 26×26 pixel, tâm bấm ở giữa).
   - Khi ô nhận focus chỉnh sửa: Con trỏ chuyển thành **chữ I (I-beam)**, áp dụng đồng bộ cho cả các thành phần template con bên trong TextBox.
   - Khi rời ô: Con trỏ trở về trạng thái chữ thập.

3. **Chọn vùng hình chữ nhật (Cell Range Selection), Clipboard & Xóa dữ liệu vùng**:
   - Nhấp và kéo chuột qua nhiều ô để chọn vùng hình chữ nhật (tô nền xanh nhạt `#DBEAFE`, viền xanh `#2563EB`). Tự động cuộn bảng khi kéo chuột sát mép trên/dưới.
   - **Xóa dữ liệu vùng ô (`Delete` / `Backspace`)**: Khi một ô hoặc vùng ô được chọn ở chế độ bảng, nhấn phím `Delete` hoặc `Backspace` sẽ xóa sạch toàn bộ giá trị trong vùng. Các ô thuộc dòng nhóm, chỉ tiêu tính toán công thức và cột cố định không được phép sửa sẽ tự động được bỏ qua. Riêng với dòng con thêm động, 4 cột cố định (STT, Mã, Tên, ĐVT) vẫn được phép xóa. Khi đang sửa chữ trong ô, phím vẫn xóa text/vùng bôi đen của TextBox bình thường. Toàn bộ thao tác xóa vùng được gói vào **1 bước Undo/Redo duy nhất**; tự động tính lại công thức, chiều cao dòng và thống kê.
   - **Ctrl+C**: Nếu người dùng đang bôi đen một phần văn bản trong ô, ưu tiên sao chép phần văn bản đó. Nếu chỉ nhấp chọn ô, sao chép giá trị ô. Nếu chọn một vùng nhiều ô, sao chép định dạng TSV chuẩn để dán sang Excel.
   - **Ctrl+V**: Phân tích dòng (`\r\n`, `\n`) và tab (`\t`) để dán dữ liệu vào bảng, tự động bỏ qua các dòng cha/chỉ đọc và ghi lại toàn bộ thay đổi thành **1 bước Undo/Redo duy nhất**.

4. **Quản lý dữ liệu chuỗi & Bộ đếm ký tự thời gian thực**:
   - Dòng có chứa ô dữ liệu chuỗi tự động có chiều cao tối thiểu 52px (dòng số giữ nguyên 38px).
   - Hiển thị bộ đếm ký tự `{Độ dài hiện tại}/{MaxLength}` ở góc dưới ô. Khi vượt quá độ dài tối đa, bộ đếm và viền ô chuyển sang **màu đỏ cảnh báo (`#DC2626`)**.
   - Tự động **chặn lệnh Lưu và Trình lãnh đạo** nếu có ô vượt quá số ký tự cho phép, bảo vệ cơ sở dữ liệu IOC khỏi lỗi tràn bộ đệm Oracle.

5. **Định dạng số tiếng Việt & Phân định kiểu cột (`ReportValueCodec`)**:
   - Cột số hiển thị phân cách hàng nghìn bằng dấu chấm `.` và thập phân bằng dấu phẩy `,`. Khi focus chỉnh sửa, dấu chấm nghìn tự động ẩn để thao tác thuận tiện.
   - Cột chuỗi giữ nguyên 100% định dạng: không cắt số 0 ở đầu, không chuyển các chuỗi như `1.234`, `123,456`, dấu `-` thành số thực.

6. **Vị trí và số thứ tự khi thêm/xóa chỉ tiêu con**:
   - Nhấn nút (+) ở dòng cha sẽ thêm chỉ tiêu con vào **cuối nhóm con của cha đó**, ngay trước nhóm kế tiếp (nếu nhóm chưa có con thì thêm ngay sau cha).
   - Nhấn nút (+) ở dòng con sẽ chèn ngay bên dưới dòng con được chọn.
   - STT của dòng mới tạo **mặc định để rỗng** để người dùng chủ động đánh số.
   - Khi xóa dòng con, hệ thống **không tự ý đánh lại STT** các dòng còn lại, bảo toàn số thứ tự đã nhập tay và không tự điền vào các ô đang trống.

7. **Hợp nhất dữ liệu thông minh (`IndicatorSaveMerge`) & Hiển thị xung đột khi Lưu**:
   - Trước khi lưu lên máy chủ (`FNC003_P220`), hệ thống tải ngầm dữ liệu mới nhất từ IOC: các ô người dùng chưa sửa sẽ được tự động cập nhật số liệu mới nhất từ máy chủ (kể cả ô bị xóa rỗng trên server); các ô người dùng đã sửa được giữ nguyên bên trên dữ liệu mới.
   - **Nhận diện xung đột**: Chỉ báo xung đột khi số liệu trên máy chủ đã thay đổi so với thời điểm tải bảng VÀ khác với giá trị người dùng đang nhập (giá trị số đối chiếu theo giá trị thực, chuỗi đối chiếu nguyên văn).
   - **Giao diện xung đột**: Ô bị xung đột giữ viền đỏ cảnh báo ngay cả khi đang chọn. Tooltip hiển thị: *"Xung đột với dữ liệu của người khác. Nhấn đúp vào để chọn giá trị cần giữ."* Chỉ khi nhấp đúp chuột mới mở hộp thoại giải quyết xung đột (giữ giá trị của tôi hoặc nhận giá trị người khác); focus bàn phím không tự bật hộp thoại. Nhấn Lưu lại khi chưa giải quyết sẽ tiếp tục phát hiện xung đột chứ không tự ý bỏ qua.

8. **Bảo toàn chỉ tiêu mới và đối chiếu snapshot (`IndicatorSnapshotIndex`)**:
   - Các dòng chỉ tiêu mới tạo nhận ID tạm thời `-1`. Sau khi lưu thành công và IOC cấp ID thật, hệ thống đối chiếu theo mã chỉ tiêu để khôi phục chính xác trạng thái và giá trị đã lưu.

---

## 6. Xuất Excel Hàng Loạt & Đóng Gói Tệp ZIP

Tính năng xuất Excel hàng loạt từ màn hình chính cho phép đóng gói dữ liệu của nhiều báo cáo vào một tệp nén duy nhất:

- **Phạm vi hỗ trợ**: Sử dụng chung tại cả 5 phân hệ (Nhập báo cáo, Gửi báo cáo, Theo dõi trạng thái, Duyệt báo cáo, Tổng hợp báo cáo).
- **Quy tắc xuất cột Mã chỉ tiêu cha (`ReportExcelExporter`)**:
  - Chỉ tạo cột **Mã chỉ tiêu cha** (`ParentCode`) nếu báo cáo có chỉ tiêu cho phép thêm dòng con (`AllowAddRow = true`) hoặc tồn tại dòng con động (`IsSubInd = true`), cùng điều kiện với nút (+) thêm dòng trên giao diện.
  - Các báo cáo chỉ có phân cấp cây cố định sẽ không sinh cột này, không để lại tiêu đề rỗng, độ rộng hay viền thừa; giữ nguyên cấu trúc cột dữ liệu sạch sẽ cho người dùng. Quy tắc này áp dụng đồng nhất cho cả xuất báo cáo đơn lẻ và đóng gói hàng loạt trong tệp ZIP.
- **Quy trình thực thi**:
  1. Người dùng tích chọn các báo cáo cần xuất (kể cả các dòng con trong nhóm đang thu gọn).
  2. Hệ thống tải dữ liệu từng báo cáo từ IOC qua [`ReportEditViewModel`](file:///d:/VSR/VSR/VSR/ViewModels/ReportEditViewModel.cs) và xuất thành từng file XLSX qua [`ReportExcelExporter`](file:///d:/VSR/VSR/VSR/Services/ReportExcelExporter.cs).
  3. [`ReportArchiveExporter`](file:///d:/VSR/VSR/VSR/Services/ReportArchiveExporter.cs) đóng gói các file XLSX vào tệp ZIP tạm thời trong thư mục temp của hệ thống.
  4. Hộp thoại cho phép người dùng chọn vị trí và đặt tên tệp (mặc định: `Báo cáo.zip`).
  5. Nếu tệp đích đã tồn tại, yêu cầu người dùng xác nhận ghi đè.
  6. Sao chép ZIP sang tệp tạm cùng thư mục đích rồi thay thế vào tệp chính thức. Nếu tệp đang bị khóa bởi ứng dụng khác (mã lỗi `HResult` 32 hoặc 33), hệ thống thông báo yêu cầu đóng tệp và cho phép thử lưu lại ngay mà không cần tải lại dữ liệu từ máy chủ.

---

## 7. Cơ Chế Bảo Mật & Quản Lý Kết Nối Mạng

1. **Mã hóa tài khoản bằng Windows DPAPI ([`CredentialFileCodec.cs`](file:///d:/VSR/VSR/VSR/Services/CredentialFileCodec.cs))**:
   - Mật khẩu lưu trong `saved_account.json` được mã hóa bằng Windows Data Protection API với phạm vi `DataProtectionScope.CurrentUser`.
   - Quá trình ghi tệp tài khoản được thực hiện qua tệp tạm `.tmp` và khóa tuần tự hóa (`SemaphoreSlim`), chống lỗi xung đột hoặc hỏng tệp khi mất điện/tắt máy đột ngột.
   - Tự động chuyển đổi định dạng tài khoản cũ sang bản mã hóa DPAPI khi đọc lần đầu.

2. **Connection Pooling & Cách ly Cookie ([`IocHttp.cs`](file:///d:/VSR/VSR/VSR/Services/IocHttp.cs))**:
   - Sử dụng `SocketsHttpHandler` dùng chung cho toàn bộ các lời gọi dịch vụ báo cáo:
     - Thời gian sống kết nối tối đa: 5 phút (`PooledConnectionLifetime`).
     - Thời gian nhàn rỗi đóng kết nối: 2 phút (`PooledConnectionIdleTimeout`).
     - Giới hạn kết nối đồng thời: 20 kết nối mỗi máy chủ.
   - Thuộc tính `UseCookies = false`: Header cookie được gắn riêng trên từng request của phiên đăng nhập tương ứng, không lưu cookie trong handler chung, đảm bảo cách ly tuyệt đối giữa các tài khoản.
   - Bỏ toàn bộ các cơ chế bỏ qua chứng chỉ HTTPS; sử dụng xác thực chứng chỉ mặc định của hệ điều hành.

3. **Xử lý phản hồi lỗi & Nhận diện phiên làm việc ([`IocResponse.cs`](file:///d:/VSR/VSR/VSR/Services/IocResponse.cs))**:
   - Các phản hồi mã trạng thái HTTP 401, 403, 500 hoặc nội dung HTML chứa trang đăng nhập được tự động chuẩn hóa thành thông báo: *"Có thể đã hết phiên đăng nhập. Hãy thử đăng xuất và đăng nhập lại."*
   - Các lỗi mạng khác (HTTP 502, 503) trả về lỗi rõ ràng thay vì kết quả rỗng, tránh hiểu lầm là không có dữ liệu.

4. **Quản lý vòng đời & Tự động dọn dẹp thông báo ([`NotificationRetention.cs`](file:///d:/VSR/VSR/VSR/Helpers/NotificationRetention.cs))**:
   - **Cửa sổ hiển thị lịch sử**: Danh sách thông báo chưa đọc, đã đọc và bộ nhớ đệm đối chiếu lấy trong phạm vi 2 năm tính từ ngày hiện tại (`AddYears(-2)` đến hôm nay). Số lượng thông báo chưa đọc (badge) dùng cùng khoảng thời gian này thay vì đếm toàn bộ lịch sử.
   - **Tự động dọn dẹp khi đăng nhập (`NotificationCenter.InitializeForLoginAsync`)**: Chạy ngầm một lần duy nhất ngay sau khi đăng nhập thành công (song song với tải danh mục báo cáo). Thao tác mở bảng thông báo hoặc làm mới thông thường không kích hoạt lại tiến trình dọn dẹp.
   - **Điều kiện xóa thông báo cũ**: Chỉ xóa các thông báo thỏa mãn đồng thời: trạng thái đã đọc (`MSG_STATUS = 2`), có `MSG_ID` hợp lệ (> 0) và ngày gửi cũ hơn 1 năm tính từ ngày hiện tại (`sent.Date < today.AddYears(-1)`). Giữ nguyên tuyệt đối các thông báo chưa đọc, thông báo vừa tròn 1 năm hoặc thiếu thông tin ngày gửi.
   - **Cơ chế xóa bảo trì theo lô**: Hệ thống thực hiện truy vấn riêng lấy thông báo đã đọc từ mốc lịch sử (1990) đến trước mốc 1 năm (để dọn sạch cả các mục nằm ngoài phạm vi hiển thị 2 năm). Loại bỏ ID trùng lặp, gửi lệnh xóa tối đa 100 ID mỗi request qua `ADM023_U11`. Tự động kiểm tra phiên và dừng lại ngay nếu người dùng đổi phiên/đăng xuất hoặc gặp lỗi mạng. Lỗi dọn dẹp được ghi nhận tại trạng thái thông báo và tự động thử lại ở lần đăng nhập kế tiếp.

---

## 8. Danh Mục Các Thủ Tục Stored Procedure IOC Chuẩn

Toàn bộ dữ liệu được truy vấn và cập nhật trực tiếp qua các thủ tục Stored Procedure chính thức của IOC Hà Tĩnh:

| Stored Procedure | Fcode | Phương thức / Chức năng trong VSR Client |
| :--- | :---: | :--- |
| `FNC002_S107_1` | `FNC002` | Tải danh sách báo cáo cần nhập liệu (Tab 1) |
| `FNC010_S22_2` | `FNC010` | Tải danh sách báo cáo đã trình duyệt / đã gửi (Tab 2) |
| `FNC010_S24` | `FNC010` | Tải danh sách theo dõi trạng thái báo cáo (Tab 3) |
| `FNC010_S20` | `FNC010` | Tải danh sách báo cáo chờ duyệt cấp trên (Tab 4) |
| `FNC002_S08` | `FNC002` | Tải danh sách biểu mẫu tổng hợp báo cáo (Tab 5) |
| `FNC003_P03` | `FNC003` | Lấy thuộc tính cấu trúc gốc `ATTR_ID`, `TOP_IND_ID`, `SUBMIT_TYPE` |
| `FNC003_S101` / `S13` | `FNC003` | Lấy danh sách tiêu đề cột động và độ rộng cột |
| `FNC003_P105` | `FNC003` | Lấy danh sách chỉ tiêu và số liệu chi tiết theo kỳ |
| `FNC003_S202` | `FNC003` | Lấy danh sách công thức tính toán động của các chỉ tiêu |
| `FNC003_P220` | `FNC003` | Lưu số liệu báo cáo và số liệu tổng hợp lên máy chủ |
| `FNC003_P09` | `FNC003` | Xóa chỉ tiêu con khỏi máy chủ IOC |
| `FNC006_S200` | `FNC006` | Tra cứu danh sách đơn vị cấp dưới được giao và trạng thái gửi |
| `FNC010_P23` | `FNC010` | Trình lãnh đạo (`State = 2`), Gửi yêu cầu đính chính từng báo cáo (`State = 6`). Đính chính hàng loạt phía VSR hiện fan-out nhiều request đơn có giới hạn đồng thời vì capture chưa ghi nhận endpoint bulk riêng. |
| `FNC010_P19` | `FNC010` | Thao tác hàng loạt: Phê duyệt (`State = 4`), Từ chối (`State = 8`), Gửi (`State = 3`) |
| `ADM023_S03_01` | `ADM023` | Lấy tổng số lượng thông báo chưa đọc (`READ_CNT`) |
| `ADM023_S05` | `ADM023` | Tải danh sách thông báo theo bộ lọc (Chưa đọc, Đã đọc) |
| `ADM023_I10` | `ADM023` | Đồng bộ dữ liệu thông báo mới vào bảng thông báo người nhận |
| `ADM023_U11` | `ADM023` | Đánh dấu đã đọc hoặc xóa danh sách thông báo theo `MSG_ID` |

---

## 9. Bộ Kiểm Tra Tự Động & Hồi Quy (`Tests/VSR.RegressionTests`)

Dự án kiểm tra hồi quy độc lập tại [`Tests/VSR.RegressionTests/`](file:///d:/VSR/VSR/Tests/VSR.RegressionTests/) giúp đảm bảo tính ổn định và chống tái phát lỗi khi bảo trì, nâng cấp phần mềm.

### 9.1. Danh Sách 53 Kiểm Tra Tự Động

1. **Khôi phục chỉ tiêu mới, Bố cục dòng & Thao tác dòng con**:
   - 3 dòng mới gán ID thật và đổi thứ tự khi tải lại.
   - Khớp chính xác dòng cũ theo ID khi đổi mã.
   - Khóa mã trùng hoặc rỗng không khôi phục nhầm dòng khác.
   - Ô chuỗi có không gian cho bộ đếm ký tự mà không làm tăng chiều cao ô số.
   - Thêm dòng con để trống STT, bảo toàn STT nhập tay và không tự đánh lại STT khi xóa dòng.
2. **Xử lý dữ liệu, Phản hồi lưu, Bảo mật & Xung đột dữ liệu**:
   - Dữ liệu chuỗi giữ nguyên vẹn giá trị gốc; số thực chuẩn hóa đúng định dạng.
   - Chỉ phản hồi có `MSG_CODE = 1` mới được xác nhận lưu thành công.
   - Xử lý mã lỗi HTTP 401/403/500/503 thành thông báo hợp lý, không trả danh sách rỗng.
   - Chuyển đổi mật khẩu cũ sang DPAPI an toàn, không làm mất tài khoản.
   - Phân định danh tính thông báo theo mã, kỳ và đơn vị.
   - Thao tác chọn 2.000 dòng cập nhật bộ đếm một lần duy nhất.
   - Thay đổi bộ lọc nhanh hoặc đổi phiên không bị dữ liệu cũ ghi đè.
   - Bộ nhớ đệm lịch sử đã đọc chia sẻ request đang chạy và cách ly theo phiên.
   - Transport HTTP dùng chung không chia sẻ cookie giữa các tài khoản.
   - Từ chối kết nối đến máy chủ HTTPS có chứng chỉ không tin cậy.
   - Hợp nhất dữ liệu mới từ máy chủ, giữ nguyên ô đã sửa và bảo toàn quyết định xung đột khi lưu lại.
   - Bỏ qua xung đột đối với ô trùng giá trị, giữ nguyên khác biệt chuỗi và bảo toàn dòng mới tạo.
3. **Module phụ trợ, Clipboard & Lưu trữ file**:
   - Hủy bỏ các callback ẩn toast cũ khi hiển thị thông báo mới hoặc đóng cửa sổ.
   - Sao chép một ô hoặc vùng ô chữ nhật giữ nguyên ô trống.
   - Dán clipboard qua dòng chỉ đọc bảo toàn vị trí hàng và tạo 1 bước Undo.
   - Phím Delete/Backspace xóa toàn bộ ô cho phép sửa trong vùng chọn, gói vào 1 bước Undo/Redo.
   - Xuất Excel giữ đúng kiểu dữ liệu, định dạng số và ánh xạ cây cha–con.
   - Chỉ sinh cột Mã chỉ tiêu cha khi báo cáo hỗ trợ thêm dòng con động.
   - Đóng gói ZIP xử lý an toàn khi trùng tên, khóa tệp và lưu lại sau khi đóng tệp.
4. **Quy tắc tính toán, Danh sách, Thông báo & Giao diện Headless**:
   - Động cơ công thức tính đúng SUM/AVG/MAX/MIN và biểu thức động dưới locale tiếng Việt.
   - Công thức rỗng/lỗi giữ nguyên rỗng, không tự động cộng dồn các dòng cha thông thường.
   - Metadata chu kỳ xử lý đúng chuyển năm, quý, 6 tháng và năm nhuận.
   - Bộ dựng danh sách lọc độc lập 5 tab, tìm kiếm, báo cáo hết hạn Tab 3 và trạng thái đính chính.
   - Nhóm thu gọn bảo toàn trạng thái chọn con và tháo gỡ sự kiện khi đổi danh sách.
   - Lịch sử Undo/Redo xóa đúng nhánh redo cũ khi có thay đổi mới.
   - Trạng thái điều hướng theo dõi đúng tab hiện tại độc lập với dữ liệu bảng.
   - Nhập Excel khớp chỉ tiêu bị đổi thứ tự; so sánh Excel không làm thay đổi dữ liệu hiện hữu.
   - Tra cứu đơn vị FNC006_S200 sử dụng đúng phiên và tham số, xử lý lỗi kết nối hợp lệ.
   - Danh sách đơn vị nội bộ rỗng không tự động dùng cơ chế cũ hay tạo trạng thái giả.
   - Lỗi HTTP/phiên/JSON khi tra cứu đơn vị được chuyển tiếp chính xác mà không thử lại kiểu cũ.
   - Từ chối tra cứu đơn vị khi thiếu phiên, mã báo cáo hoặc kỳ trước khi gửi request.
   - Giới hạn lịch sử thông báo 2 năm, bảo vệ thông báo chưa đọc, mốc ranh giới và ngày/trạng thái không rõ.
   - Dọn dẹp lịch sử thông báo khi đăng nhập dọn các mục cũ hơn 2 năm theo lô giới hạn (tối đa 100).
   - Tự động dừng dọn dẹp thông báo khi đăng xuất, lỗi mạng hoặc số lượng xóa chưa hoàn tất.
   - Quá trình đăng nhập chỉ khởi tạo dọn dẹp một lần duy nhất; làm mới danh sách giữ nguyên cửa sổ 2 năm.
   - Danh sách thông báo thực và số đếm huy hiệu chưa đọc cùng sử dụng cửa sổ trượt 2 năm.
   - Khi duyệt hoặc từ chối yêu cầu đính chính, chỉ thông báo yêu cầu đính chính tương ứng của báo cáo được đánh dấu đã đọc; thông báo khác cùng báo cáo không bị tác động.
   - Đính chính hàng loạt không gọi API khi toàn bộ dòng chọn không đủ điều kiện.
   - Mỗi báo cáo đủ điều kiện tạo đúng một request đính chính riêng.
   - Lỗi một phần được tổng hợp mà không làm mất kết quả thành công của các báo cáo khác.
   - Số request đính chính chạy đồng thời luôn nằm trong giới hạn cấu hình.
   - Khởi tạo XAML MainWindow với các ViewModel con thành phần.
   - Bốn cột cố định hiển thị con trỏ chữ thập khi rê chuột, chữ I khi sửa và chữ thập khi rời ô.
   - Tái dựng cột bảng dữ liệu bảo toàn nội dung ô chuỗi và con trỏ chuột.

### 9.2. Hướng Dẫn Chạy Kiểm Tra

Dự án test là chương trình Console trả mã thoát (`ExitCode = 0` khi toàn bộ test pass; khác `0` khi có lỗi):

```powershell
# Chạy toàn bộ 53 kiểm tra tự động
dotnet run --project Tests/VSR.RegressionTests/VSR.RegressionTests.csproj
```

---

## 10. Hướng Dẫn Biên Dịch & Chạy Ứng Dụng

Yêu cầu môi trường: **.NET 10 SDK** trở lên trên hệ điều hành Windows 10/11.

```powershell
# Di chuyển vào thư mục dự án
cd "d:\VSR\VSR\VSR"

# Khôi phục dependencies & biên dịch mã nguồn
dotnet build

# Chạy ứng dụng trực tiếp
dotnet run
```

## Cập nhật thông báo khi thao tác báo cáo (30/09/2026)

- Sửa 02/10/2026 (áp dụng cả VSR/VSR2): phân loại thông báo theo sự kiện `ACTION_NAME`, sau đó `ACTION`; chỉ dùng `STATE_ID` khi thiếu sự kiện. `STATE_ID` có thể đã chuyển sang gửi/duyệt do thao tác trên web, nên thông báo cũ **đã trình** vẫn phải đối chiếu với tab **Gửi báo cáo**. Nếu không còn báo cáo tương ứng thì đánh dấu đã đọc qua `ADM023_U07`, tải lại danh sách chưa đọc để xác nhận server đã cập nhật và dùng danh sách xác nhận làm badge. Request đếm bắt đầu trước khi dọn không được ghi đè số mới. Lỗi cập nhật/xác nhận hiển thị rõ và không ẩn thông báo cục bộ. Đổi phiên đăng nhập đưa bộ lọc thông báo về Chưa đọc để chạy đối chiếu.
- Kiểm thử bổ sung mô phỏng 10 báo cáo đã trình được gửi trên web, giữ một báo cáo còn chờ gửi, phản hồi số cập nhật bằng 0 nhưng đã lưu, server không lưu, lỗi HTTP 200/phiên và request badge về chậm. Bộ regression hỗ trợ chọn VSR2 bằng `-p:VsrProject=../../VSR2/VSR.csproj`.

- Cập nhật 02/10/2026: mỗi báo cáo/kỳ chỉ tính thông báo gần nhất, ưu tiên INPUT_GRANT_ID nếu có. Thông báo đã trình từ Sở và đã duyệt từ Tỉnh không tách theo đơn vị gửi; thông báo cũ chuyển sang đã đọc. Các yêu cầu duyệt cấp dưới vẫn phân biệt đơn vị. Badge nhóm đếm số báo cáo có thông báo mới, không đếm số thông báo.

- Các thao tác hàng loạt đánh dấu đã đọc thông báo liên quan; xuất Excel thực hiện sau khi lưu ZIP thành công, tổng hợp và xử lý đính chính dùng danh sách báo cáo thành công.
- Đồng ý/từ chối yêu cầu đính chính đều đánh dấu thông báo tương ứng sau khi xử lý.
- Khi tải thông báo chưa đọc, đối chiếu với danh sách đầy đủ của mục liên quan (kể cả báo cáo đã duyệt), không dùng bộ lọc giao diện. Thông báo không còn báo cáo tương ứng được đánh dấu đã đọc. Nếu không có quyền hoặc API lỗi, không kết luận thông báo đã cũ. Tiếp tục ưu tiên thông báo mới nhất theo báo cáo/kỳ/đơn vị.
- Nút × chỉ ghi trạng thái lên máy chủ rồi cập nhật bộ nhớ tại chỗ và huy hiệu; lỗi giữ nguyên thông báo. Đọc tất cả/làm mới tải lại danh sách.
- Thao tác báo cáo tìm thông báo chưa đọc độc lập với tab thông báo đang xem. Các tác vụ I/O tải thông báo và thao tác báo cáo chạy bất đồng bộ, không khóa giao diện.
- Regression test bổ sung: × không fetch lại; lỗi × giữ danh sách; thông báo giao cũ được đọc nhưng trình hiện tại được giữ; lỗi API báo cáo không dọn nhầm; tương tác không phụ thuộc danh sách đang hiển thị.

---

## 11. Kiến Trúc & Tiến Độ Phát Triển Phiên Bản Mobile (VSR Mobile / VSR2)

- Giao diện chỉnh sửa mobile (02/10/2026): bỏ tìm kiếm chỉ tiêu, hiển thị trạng thái ngay sau tên đơn vị ở header. Chuyển Hoàn tác, Kỳ trước, Lưu, Trình lãnh đạo và các thao tác tổng hợp vào thanh chức năng dưới header, tự xuống dòng trên màn hình nhỏ. Bỏ thanh nút dưới đáy để dành thêm diện tích cho dữ liệu; các nút vẫn hiển thị theo quyền tài khoản.

> **Mục tiêu**: Xây dựng phiên bản di động (Mobile App) dành cho điện thoại thông minh (Android / iOS) với tên ứng dụng hiển thị là **VSR**, tương thích với hệ thống IOC Hà Tĩnh, kế thừa toàn bộ dịch vụ nghiệp vụ C# hiện hữu.

### 11.1. Lộ Trình Phát Triển 4 Bước
1. **Bước 1 (Đã hoàn thành - 02/10/2026)**: Đa nền tảng hóa cơ chế bảo mật tài khoản ([`CredentialFileCodec.cs`](file:///d:/VSR/VSR/VSR2/Services/CredentialFileCodec.cs)).
   - Thay thế việc ép buộc Windows DPAPI bằng cơ chế mã hóa xác thực **AES-256 GCM** chuẩn quốc tế (`aes:v1:`) khi ứng dụng chạy trên Android/iOS/Linux.
   - Quản lý khóa thiết bị độc lập `.device_key` trong thư mục dữ liệu cục bộ riêng biệt của ứng dụng (Sandbox).
   - Bảo toàn 100% tính tương thích ngược với DPAPI khi chạy trên hệ điều hành Windows.
   - Vượt qua toàn bộ 54/54 kiểm tra hồi quy tự động (`PASS 100%`).
2. **Bước 2 (Đã hoàn thành - 02/10/2026)**: Hỗ trợ vòng đời di động `ISingleViewApplicationLifetime` & Bộ điều khiển `MobileMainView`:
   - Cấu hình [`App.axaml.cs`](file:///d:/VSR/VSR/VSR2/App.axaml.cs) tự động nhận diện: Khi chạy trên Android / iOS sẽ gán `singleView.MainView = new MobileMainView()`.
   - Xây dựng thành phần giao diện di động [`Views/Mobile/MobileMainView.axaml`](file:///d:/VSR/VSR/VSR2/Views/Mobile/MobileMainView.axaml) (UserControl) hỗ trợ cả màn hình Đăng nhập di động, Thanh AppBar, Bộ lọc, Danh sách báo cáo dạng Thẻ (Cards), Bottom Navigation Bar theo quyền tài khoản và Drawer/Hộp thoại Modal không phụ thuộc vào `Window.ShowDialog`.
   - Tạo cửa sổ giả lập [`Views/Mobile/MobileSimulatorWindow.axaml`](file:///d:/VSR/VSR/VSR2/Views/Mobile/MobileSimulatorWindow.axaml) cho phép kiểm tra trực tiếp giao diện điện thoại (412 × 850) ngay trên máy tính bằng lệnh `dotnet run -- --mobile`.
   - Vượt qua toàn bộ 54/54 kiểm tra hồi quy tự động (`PASS 100%`).
3. **Bước 3 (Đã hoàn thành - 02/10/2026)**: Hoàn thiện màn hình chi tiết báo cáo và nhập liệu cảm ứng trên điện thoại di động:
   - **Mô hình dữ liệu ô 2 chiều**: Xây dựng [`Models/IndicatorColumnCell.cs`](file:///d:/VSR/VSR/VSR2/Models/IndicatorColumnCell.cs) và [`Models/IndicatorMobileItem.cs`](file:///d:/VSR/VSR/VSR2/Models/IndicatorMobileItem.cs). Mỗi chỉ tiêu được hiển thị dưới dạng thẻ cảm ứng (Card) với tiêu đề, ĐVT, huy hiệu tính toán tự động `⚙️ Tính` và danh sách các ô nhập liệu theo từng cột số liệu IOC. Tự động chuyển đổi màu nền `#FFFFFF` (ô được nhập) và `#F8FAFC` (ô khóa/tự động tính).
   - **Tương tác động & Tự động tính công thức**: Khi thay đổi giá trị trong bất kỳ ô nào, hệ thống kích hoạt công cụ tính toán công thức thời gian thực (`RecalculateFormulas`), tự động cập nhật lại các chỉ tiêu tổng và tỷ lệ.
   - **Bộ điều khiển chi tiết di động**: Xây dựng [`ViewModels/MobileReportDetailViewModel.cs`](file:///d:/VSR/VSR/VSR2/ViewModels/MobileReportDetailViewModel.cs) bao bọc toàn bộ logic của `ReportEditViewModel`:
     - Tải danh sách chỉ tiêu và header cột động từ API IOC.
     - Lọc / Tìm kiếm nhanh chỉ tiêu theo tên hoặc mã.
     - Lấy số liệu kỳ trước (`GetPrePeriodDataAsync`).
     - Hỗ trợ hoàn tác nhanh thao tác chỉnh sửa gần nhất (`Undo`).
     - Lưu số liệu lên máy chủ IOC (`SaveAsync`).
     - Hỗ trợ báo cáo tổng hợp: Chạy tổng hợp số liệu từ các đơn vị cấp dưới (`AggregateAsync`) và tra cứu tiến độ nộp của các đơn vị trực thuộc (`GetAssignedUnitsStatusAsync`).
     - Trình lãnh đạo phê duyệt (`SubmitToLeaderAsync`).
   - **Giao diện chi tiết báo cáo**: Xây dựng [`Views/Mobile/MobileReportDetailView.axaml`](file:///d:/VSR/VSR/VSR2/Views/Mobile/MobileReportDetailView.axaml) & [`.cs`](file:///d:/VSR/VSR/VSR2/Views/Mobile/MobileReportDetailView.axaml.cs):
     - App Bar trên cùng với nút quay lại danh sách `←`, tiêu đề báo cáo, kỳ báo cáo, đơn vị, nút hoàn tác `↩`, nút `📥 Kỳ trước`, nút `⚡ Tổng hợp` và nút `💾 Lưu`.
     - Thanh trạng thái tiến độ điền (ví dụ: `Đã điền: 15/20 chỉ tiêu`), thanh tiến độ tải/lưu, huy hiệu trạng thái báo cáo và ô tìm kiếm chỉ tiêu nhanh.
     - Vùng danh sách thẻ chỉ tiêu cảm ứng cuộn dọc mượt mà, phân cấp nhóm cha (`📁 Header`) và nhóm con rõ ràng.
     - Thanh nút hành động cố định dưới đáy: Nút `🚀 TRÌNH LÃNH ĐẠO` đối với báo cáo nhập liệu; nút `⚡ TỔNG HỢP TỪ CÁC ĐƠN VỊ` và `🏢 Đơn vị` đối với báo cáo tổng hợp.
     - Hộp thoại Modal `SubmitConfirmOverlay` chuẩn di động xác nhận trình duyệt và cho phép chuyên viên nhập ý kiến trình gửi lên lãnh đạo.
     - Drawer trượt dưới đáy `UnitsStatusDrawer` hiển thị danh sách và tiến độ nộp báo cáo của các đơn vị trực thuộc (Đã duyệt, Đã gửi, Chưa gửi,...).
   - **Tích hợp vào luồng ứng dụng chính**: Nhúng `DetailViewPanel` vào [`Views/Mobile/MobileMainView.axaml`](file:///d:/VSR/VSR/VSR2/Views/Mobile/MobileMainView.axaml), mở khi bấm nút "✏️ Nhập / Xem" trên từng thẻ báo cáo và tự động làm mới danh sách khi quay lại.
   - **Sửa lỗi mobile 02/10/2026**: `MobileMainView` gọi `MainViewModel.InitializeAsync()` khi được gắn vào cây giao diện, đồng bộ vòng đời khởi tạo với bản desktop.
   - Danh sách mobile dùng cùng cấu trúc nhóm với VSR desktop: màn hình chính chỉ hiển thị **dòng cha/biểu mẫu** cùng số chu kỳ và các badge trạng thái; bấm **Xem các kỳ** mới mở danh sách chu kỳ của biểu mẫu, sau đó mới vào màn hình Nhập/Xem chi tiết. `MobileReports` giữ các group header do `ReportListBuilder` tạo nên vẫn khắc phục được trường hợp API có dữ liệu nhưng mobile hiển thị 0 báo cáo mà không phải flatten toàn bộ chu kỳ ra màn hình chính.
   - Khi đăng nhập, Trung tâm thông báo đối chiếu thông báo chưa đọc với snapshot báo cáo thực tế của từng tab. Thông báo **đã trình** nhưng báo cáo đã được gửi đi trên web và không còn trong tab **Gửi báo cáo** được tự động đánh dấu đã đọc qua IOC; sau khi dọn xong ứng dụng lấy lại badge chưa đọc từ server để tránh số cũ ghi đè do các request chạy song song.
   - Màn hình chỉ tiêu mobile dành toàn bộ chiều ngang cho STT + tên chỉ tiêu, đưa ĐVT/badge tự động tính xuống dòng riêng và hiển thị mỗi cột dữ liệu theo bố cục nhãn trên - ô giá trị dưới. Ô chỉ đọc dùng `IsReadOnly` với màu nền sáng thay vì trạng thái disabled xám đậm; quyền sửa được khóa ngay trong `IndicatorColumnCell`.
   - Bottom Navigation được sinh động từ quyền `AuthSession`. Tài khoản nhập dữ liệu chỉ có **Nhập / Gửi / Theo dõi / Hết hạn**; tab **Hết hạn** dùng cùng quyền với Theo dõi. Tài khoản không có quyền Duyệt/Tổng hợp sẽ không thấy và cũng không thể gọi trực tiếp các tab đó từ ViewModel.
   - Nút Làm mới/Đăng xuất trên mobile dùng event handler thực thay cho việc bind method vào `Command`. Màn hình chi tiết kiểm tra quyền trước khi sửa, lưu, lấy kỳ trước, trình lãnh đạo hoặc tổng hợp.
   - Mobile hiển thị `StatusMessage` của quá trình tải danh sách để lỗi API/phiên đăng nhập không bị hiểu nhầm thành danh sách rỗng.
   - Vượt qua kiểm thử biên dịch và toàn bộ 54/54 kiểm tra hồi quy tự động (`PASS 100%`).
4. **Bước 4 (Tiếp theo)**: Đóng gói ứng dụng di động cho Android (Khởi tạo project `VSR.Android`, cấu hình `AndroidManifest.xml` với nhãn `VSR`, `MainActivity.cs`, tích hợp Firebase Cloud Messaging / thông báo đẩy nền).


