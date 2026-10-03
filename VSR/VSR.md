# VSR — Cấu trúc và cách vận hành

Tài liệu này mô tả trạng thái hiện tại của ứng dụng desktop VSR, dùng làm điểm bắt đầu cho các cuộc hội thoại và công việc bảo trì. Các quy tắc được trình bày theo chức năng, không theo lịch sử thay đổi.

## 1. Phạm vi và điểm bắt đầu

- Mã nguồn desktop: `D:\VSR\VSR\VSR`.
- Project: [VSR.csproj](D:/VSR/VSR/VSR/VSR.csproj), nền tảng `net10.0`, Avalonia UI 12.1.0, kiến trúc MVVM.
- Phiên bản khai báo hiện tại: 1.1.3. Phiên bản chạy được đọc từ assembly qua `UpdateService.AppVersion`.
- Dịch vụ IOC: `https://baocao.hatinh.gov.vn/ioc/RestService`.
- Kiểm thử: `D:\VSR\VSR\Tests\VSR.RegressionTests`.
- VSR2 là dự án mobile riêng tại `D:\VSR\VSR\VSR2`, hiện tạm dừng phát triển theo yêu cầu người dùng. Tài liệu này chỉ mô tả VSR desktop; không áp dụng thay đổi giao diện mobile sang desktop mặc định.

VSR là ứng dụng máy trạm kết nối trực tiếp IOC để nhập chỉ tiêu, trình lãnh đạo, gửi báo cáo, theo dõi, xem báo cáo hết hạn, duyệt và tổng hợp. Dữ liệu nghiệp vụ lưu trên IOC; thao tác trên website có thể làm thay đổi báo cáo mà VSR đang hiển thị, nên tải lại dữ liệu và đối chiếu thông báo là một phần của luồng vận hành.

Để nắm nhanh dự án, đọc theo thứ tự:

1. `Models/AuthSession.cs`: phiên đăng nhập và quyền.
2. `ViewModels/MainViewModel.cs`: khởi tạo, tải tab, danh sách và thông báo.
3. `Services/ReportCatalogService.cs` và `Helpers/ReportListBuilder.cs`: nguồn dữ liệu, lọc và nhóm biểu mẫu.
4. `ViewModels/NotificationCenterViewModel.cs`, `Models/NotificationItem.cs`, `Helpers/NotificationIdentity.cs`: vòng đời thông báo.
5. `ViewModels/ReportEditViewModel.cs`, các dịch vụ chỉ tiêu và `Helpers/IndicatorSaveMerge.cs`: nhập, tính toán và lưu.

## 2. Kiến trúc và vị trí mã nguồn

```mermaid
flowchart TD
    MAIN["MainWindow"] --> MAINVM["MainViewModel"]
    MAINVM --> PARTS["ReportList / Navigation / NotificationCenter"]
    EDIT["ReportEditWindow"] --> EDITVM["ReportEditViewModel"]
    LOGIN["LoginViewModel"] --> AUTH["AuthService"]
    MAINVM --> CATALOG["ReportCatalogService / ReportWorkflowService"]
    PARTS --> NOTIF["NotificationService"]
    EDITVM --> IND["IndicatorRead / IndicatorWrite / Schema / Aggregation"]
    EDITVM --> FILES["Excel / Clipboard / Snapshot / Merge / Undo"]
    CATALOG --> HTTP["IocHttp / IocResponse"]
    NOTIF --> HTTP
    IND --> HTTP
    HTTP --> IOC["IOC RestService"]
    AUTH --> WEB["IOC login.jsp / ValidateUser / manager.jsp"]
```

| Thành phần | Trách nhiệm |
|---|---|
| `Program.cs`, `App.axaml.cs`, `App.axaml` | Khởi chạy desktop, vòng đời ứng dụng và theme |
| `MainWindow.axaml`, `MainWindow.axaml.cs` ở thư mục gốc project | Đăng nhập, sidebar, danh sách báo cáo, chuông, giới thiệu phiên bản và điều phối tương tác |
| `ViewModels/MainViewModel.cs` | Giữ session, tải tab, danh sách gốc, bộ lọc, bộ đếm và làm mới |
| `ViewModels/ReportNavigationViewModel.cs` | Tiêu đề, mô tả và trạng thái hiển thị các tab |
| `ViewModels/ReportListViewModel.cs` | Chọn báo cáo, chọn nhóm, mở/thu gọn, bảo toàn lựa chọn con |
| `ViewModels/NotificationCenterViewModel.cs` | Đồng bộ, đọc, đối chiếu và dọn thông báo; badge chưa đọc |
| `ViewModels/LoginViewModel.cs` | Form đăng nhập, tài khoản đã lưu và khởi tạo đăng nhập |
| `Views/ReportEditWindow.axaml`, `.axaml.cs` | Bảng chỉ tiêu và thao tác nhập/xem/tổng hợp |
| `Views/SingleReportActions.cs`, `BatchReportActions.cs` | Thao tác một báo cáo hoặc hàng loạt và xử lý kết quả |
| `Views/ReportGridColumnBuilder.cs`, `ReportGridInteraction.cs` | Dựng cột động, focus, chọn vùng, phím và clipboard |
| `Views/ReportGridCursors.cs`, `ReportCellCursorBehavior.cs` | Con trỏ chữ thập khi chọn và chữ I khi chỉnh sửa |
| `ViewModels/ReportEditViewModel.cs` | Dữ liệu chỉ tiêu, snapshot, tính công thức, lưu, Undo/Redo |
| `Models/ReportItem.cs` | Báo cáo/kỳ, trạng thái, hạn, quyền thao tác trên dòng, dòng cha/con và badge |
| `Models/IndicatorItem.cs`, `ColumnHeaderInfo.cs` | Chỉ tiêu, dữ liệu cột động, loại số/chuỗi và cấu hình cột |
| `Models/RestServicePayload.cs` | Payload gồm `func`, `params`, `options`, `fcode`, `uuid` |
| `Services/AuthService.cs`, `CredentialFileCodec.cs` | Đăng nhập và lưu tài khoản mã hóa DPAPI |
| `Services/ReportCatalogService.cs` | Tải danh sách cho các tab theo quyền |
| `Services/ReportWorkflowService.cs`, `BatchCorrectionRequestService.cs` | Trình, gửi, duyệt, từ chối và đính chính |
| `Services/ReportSchemaService.cs`, `IndicatorReadService.cs`, `IndicatorWriteService.cs` | Cấu trúc biểu mẫu, đọc/lưu/xóa dữ liệu |
| `Services/ReportAggregationService.cs`, `ReportOrganizationService.cs` | Tổng hợp và kiểm tra tiến độ đơn vị cấp dưới |
| `Services/IndicatorFormulaEngine.cs`, `ReportMetadata.cs` | Công thức và metadata chu kỳ |
| `Services/ReportExcelImporter.cs`, `ReportExcelComparer.cs`, `ReportExcelExporter.cs`, `ReportArchiveExporter.cs` | Nhập, so sánh, xuất XLSX và đóng gói ZIP |
| `Services/ReportClipboard.cs` | Chuyển dữ liệu vùng ô sang/từ TSV |
| `Helpers/EditHistory.cs`, `IndicatorSnapshotIndex.cs`, `IndicatorSaveMerge.cs` | Undo/Redo, khôi phục dòng và hợp nhất khi lưu |
| `Helpers/ReportValueCodec.cs`, `VietnameseNumberHelper.cs`, `IndicatorRowLayout.cs` | Phân biệt số/chuỗi, định dạng và bố cục dòng |
| `Helpers/LatestRequest.cs`, `ToastLifetime.cs` | Bỏ kết quả tải cũ và quản lý vòng đời toast |
| `Services/UpdateService.cs`, `VersionIntroductionService.cs` | Cập nhật EXE và nội dung giới thiệu phiên bản |

Các hộp thoại trong `Views` xử lý ý kiến trình, lý do từ chối, duyệt đính chính, kiểm tra đơn vị, cấu hình so sánh Excel và xác nhận tài khoản. Không có lớp server nghiệp vụ riêng trong project VSR.

`ioc_fields_config.json` là cấu hình ánh xạ trường IOC và được copy vào output; `config.json` là dữ liệu danh mục tham khảo. `version_highlights.json` là resource giới thiệu phiên bản. `Assets` chứa icon/font/tài nguyên giao diện; `Account.json` không thay thế kho tài khoản mã hóa trong LocalAppData.

## 3. Đăng nhập, session và phân quyền

### 3.1. Luồng đăng nhập

`AuthService.LoginAsync` tạo HTTP client với cookie container riêng cho lượt đăng nhập:

1. GET `/ioc/login/login.jsp` để khởi tạo cookie và đọc `csrfPreventionSalt`.
2. POST `/ioc/servlet/login.ValidateUser`, gửi tài khoản, mật khẩu, thông tin RealPerson và CSRF salt lấy từ cùng phiên.
3. GET `/ioc/main/manager.jsp` để lấy UUID, user ID, org ID, org type và tenant ID.
4. Chỉ tạo `AuthSession` khi nhận được thông tin phiên cần thiết và cookie `JSESSIONID`.

Không dùng CSRF salt cố định; không coi một phản hồi HTTP thành công là đủ bằng chứng đã đăng nhập. Lỗi kết nối/khởi tạo phiên và lỗi tài khoản phải được phân biệt.

`AuthSession` giữ `CookieString`, `Uuid`, `UserId`, `OrgId`, `OrgType`, `TenantId` và `ApiUrl`. `IsAuthenticated` kiểm tra cookie và UUID có giá trị, không thay thế xác thực ở IOC.

Tài khoản lưu tại `%LOCALAPPDATA%\VNPT\saved_account.json`. Mật khẩu mã hóa bằng Windows DPAPI, phạm vi `CurrentUser`; định dạng cũ được chuyển đổi khi đọc. Ghi file dùng khóa tuần tự và file tạm.

### 3.2. Quyền giao diện hiện tại

`AuthSession.ResolveRole` suy ra vai trò từ tên tài khoản trước, rồi từ `OrgType`; đây là quy tắc phía client. IOC vẫn quyết định quyền khi xử lý request.

| Vai trò | Nhập | Gửi | Theo dõi | Hết hạn | Duyệt | Tổng hợp |
|---|---|---|---|---|---|---|
| `InputOnly` | Có | Có | Có | Có | Không | Không |
| `SubmitOnly` | Không | Có | Có | Có | Không | Không |
| `Aggregate` | Không | Có | Có | Có | Có | Có |
| `Admin` | Có | Có | Có | Có | Có | Có |

Tab Hết hạn dùng quyền của Theo dõi. Tài khoản nhập dữ liệu mặc định vào Nhập; tài khoản gửi vào Gửi; tài khoản tổng hợp vào Tổng hợp; admin vào Nhập.

### 3.3. Khởi tạo sau đăng nhập

`MainViewModel.OnLoginSuccess`:

- Đổi session và xóa dữ liệu/cache của phiên trước.
- Gán `NotificationCenter.ReportSnapshotLoader` có kiểm tra quyền.
- Tải tab mặc định.
- Tải danh sách theo dõi để đếm báo cáo hết hạn.
- Khởi tạo đồng bộ và dọn thông báo song song với tải báo cáo.

Khi chuyển tab nhanh hoặc đổi tài khoản, kết quả request cũ không được ghi đè giao diện/session mới. Các request mạng dùng bất đồng bộ; không tải tất cả tab mỗi lần chỉ để hiển thị một tab.

## 4. Sáu tab và vòng đời báo cáo

`SelectedNavIndex` là chỉ số nội bộ, không phải thứ tự hiển thị trong sidebar. Hết hạn có index 5 dù nằm cạnh Theo dõi.

| Index | Tab | Nguồn API | Phạm vi/chức năng |
|---|---|---|---|
| 0 | Nhập báo cáo số liệu | `FNC002_S107_1` | Báo cáo được nhập hoặc nhập lại; mở bảng chỉ tiêu, lấy kỳ trước, nhập Excel, lưu và trình |
| 1 | Gửi báo cáo | `FNC010_S22_2` | Báo cáo trong luồng trình/chờ xử lý gửi; xem, gửi hoặc từ chối |
| 2 | Trạng thái báo cáo đã gửi / Theo dõi | `FNC010_S24` | Báo cáo đã gửi, đã duyệt; xem, xuất Excel và yêu cầu đính chính nếu đủ điều kiện; loại báo cáo hết hạn khỏi danh sách này |
| 3 | Duyệt báo cáo | `FNC010_S20` | Báo cáo cấp dưới và yêu cầu đính chính; duyệt, từ chối; có bộ lọc báo cáo đã duyệt |
| 4 | Tổng hợp báo cáo | `FNC002_S08` | Biểu mẫu tổng hợp; tổng hợp số liệu từ đơn vị cấp dưới, kiểm tra tiến độ và trình |
| 5 | Báo cáo hết hạn | `FNC010_S24` | Chỉ các báo cáo được xác định là hết hạn |

Luồng thường gặp: **Nhập → Trình lãnh đạo → Gửi → Theo dõi → Duyệt cấp trên**. Đơn vị tổng hợp có luồng tổng hợp riêng; trả lại hoặc chấp nhận đính chính có thể mở lại báo cáo để nhập.

Một mã trạng thái không đủ để quyết định mọi hành vi: cần xét API nguồn, `Category`, tên trạng thái, cờ đính chính, hạn và quyền. Các mã thường gặp: 1 nhập/giao, 2 trình, 3 gửi, 4 duyệt; các trạng thái trả lại/đính chính được chuẩn hóa trong `ReportItem` và dịch vụ danh mục.

### 4.1. Nhóm biểu mẫu và chu kỳ

`ReportListBuilder.Build` nhận danh sách gốc, bộ lọc, thông báo và trạng thái mở/thu gọn để tạo:

- Dòng cha: biểu mẫu, `IsGroupHeader = true`, chứa `GroupChildren`, `StatusSummaries` và số báo cáo có thông báo mới.
- Dòng con: từng kỳ báo cáo, liên kết `ParentGroup`; kỳ mới nhất đứng trước.
- Badge trạng thái dòng cha: tổng số chu kỳ theo trạng thái.
- Bộ đếm danh sách: số báo cáo thực tế sau lọc, không đếm thêm dòng cha.

Bộ lọc gồm biểu mẫu, đơn vị, kỳ, trạng thái và từ khóa. Nhóm có thông báo mới mặc định mở nếu người dùng chưa đặt trạng thái; làm mới bảo toàn mở/thu gọn. Chọn cả nhóm bao gồm các con đang ẩn do thu gọn; không chỉ xử lý những dòng đang thấy trên DataGrid.

`ReportItem.IsWithinOneYear` giới hạn dữ liệu danh mục: ưu tiên ngày bắt đầu trong một năm gần đây; khi thiếu ngày hợp lệ, dùng năm trong kỳ/hạn làm fallback. Đây là giới hạn danh mục, khác cửa sổ lịch sử thông báo.

### 4.2. Báo cáo hết hạn và badge

Nguồn theo dõi lấy cả báo cáo gửi/duyệt và các báo cáo quá hạn. `MainViewModel` tách kết quả thành Theo dõi và Hết hạn.

- Ưu tiên `END_DATE` có giờ; fallback `END_DATE2` rồi `INPUT_TO`.
- Có giờ thì so sánh với `DateTime.Now`; chỉ có ngày thì hết hạn khi ngày đó đã qua.
- Báo cáo đã duyệt không chuyển thành hết hạn chỉ vì ngày kết thúc đã qua.
- Nhãn của báo cáo quá hạn chưa duyệt: **Báo cáo đã hết hạn**.
- Badge Hết hạn màu đỏ, chỉ hiện khi số lượng lớn hơn 0.
- Badge đếm từ danh sách báo cáo trả về qua `FNC010_S24`, không dùng API đếm riêng và không phụ thuộc bộ lọc đang chọn.
- Danh sách/đếm được tải khi đăng nhập và cập nhật qua các luồng tải/làm mới; không coi đây là bộ đếm push liên tục từ server.

## 5. Trung tâm thông báo và quy tắc dọn

### 5.1. Nguồn và số đếm

- `ADM023_I10`: đồng bộ thông báo vào bảng người nhận.
- `ADM023_S05`: danh sách theo bộ lọc, `readType = 1` chưa đọc, `2` đã đọc.
- `ADM023_U07`: đánh dấu đã đọc theo `MSG_ID`, không xóa.
- `ADM023_U11`: xóa thông báo.
- Badge chuông dùng số chưa đọc trong cùng cửa sổ hai năm với danh sách. `FetchUnreadNotificationCountAsync` hiện đọc danh sách qua `ADM023_S05` rồi đếm; không dùng `ADM023_S03_01` làm nguồn badge.

`NotificationReadCache` cache lịch sử đã đọc một phút, chia sẻ request đang chạy, cách ly theo session và invalid khi có thay đổi.

### 5.2. Chỉ giữ sự kiện mới nhất theo báo cáo + kỳ

`NotificationIdentity` gộp theo **tên báo cáo `OBJ_NAME` + chu kỳ `TIME_NAME`**, chuẩn hóa khoảng trắng và chữ hoa/thường:

- Không tách nhóm theo đơn vị gửi, `OBJ_ID` hoặc `INPUT_GRANT_ID`.
- Ưu tiên ngày/giờ gửi mới nhất; cùng thời điểm ưu tiên `MSG_ID` lớn hơn.
- Dùng cả lịch sử đã đọc khi đối chiếu để thông báo cũ không trở lại là mới.
- Thiếu tên hoặc kỳ thì không tự gộp.
- Thông báo cũ hơn được đánh dấu đã đọc.

Ví dụ: “đã trình” và “đã duyệt” cho cùng biểu mẫu Quý 3 là một báo cáo có sự kiện mới nhất, không phải hai báo cáo mới.

`NotificationReportMatcher` có trách nhiệm khác với khóa gộp: khớp một thông báo với dòng báo cáo cụ thể. Nó ưu tiên grant khi cả hai có ID, fallback biểu mẫu/kỳ; tại danh sách Duyệt còn đối chiếu đơn vị. Không nhầm khóa gộp thông báo với khóa xác định báo cáo để thao tác.

### 5.3. Đối chiếu thông báo với danh sách báo cáo

`NotificationItem.GetTargetCategoryIndex` phân loại theo sự kiện:

1. Xử lý hủy và các trường hợp đính chính.
2. Ưu tiên nội dung `ACTION_NAME`.
3. Khi thiếu nội dung nhận diện được, dùng `ACTION`.
4. Fallback `STATE_ID`.

`STATE_ID` có thể là trạng thái hiện tại sau thao tác trên website, còn `ACTION` là sự kiện đã phát sinh. Không dùng trạng thái hiện tại để chuyển thông báo cũ sang tab khác.

Khi tải thông báo chưa đọc, `NotificationCenterViewModel` lấy snapshot đầy đủ của tab liên quan qua `ReportSnapshotLoader`, độc lập bộ lọc giao diện. Nếu không còn báo cáo khớp, thông báo được đánh dấu đã đọc. Lỗi API hoặc thiếu quyền không được xem là bằng chứng báo cáo đã biến mất.

Ví dụ: cán bộ trình báo cáo rồi gửi trên web; thông báo **đã trình** phải đối chiếu tab **Gửi báo cáo**. Khi báo cáo không còn ở đó, VSR gọi `ADM023_U07`, tải lại danh sách chưa đọc từ IOC và cập nhật badge bằng kết quả xác nhận. Không ẩn cục bộ chỉ dựa vào HTTP 200 hay số dòng cập nhật không rõ. Lỗi ghi/xác nhận được hiển thị; request đếm bắt đầu trước khi dọn không được ghi đè số mới.

Thông báo giao cũng phải đối chiếu tab nhập/tổng hợp tương ứng. Khi báo cáo chuyển giai đoạn, hết hạn hoặc bị hủy và không còn trong danh sách đó, thông báo giao không tiếp tục tính là việc mới.

### 5.4. Badge và thao tác người dùng

- Badge tab mới dựa trên thông báo mới nhất chưa đọc của tab.
- Badge nhóm đếm số báo cáo con có thông báo mới, không đếm số bản ghi thông báo.
- Tag con **Mới** và **Đã duyệt** đều nền đỏ, chữ trắng; đây là tag sự kiện mới, khác badge trạng thái “Báo cáo đã được duyệt” màu xanh.
- Vào Theo dõi sẽ đánh dấu thông báo theo dõi đã đọc; snapshot giữ dấu mới cho phiên xem hiện tại.
- Nút × ở bộ lọc Chưa đọc chuyển thông báo sang đã đọc; ở Đã đọc xóa thông báo. Cập nhật thành công mới thay danh sách tại chỗ; lỗi giữ thông báo.
- Thao tác báo cáo tìm thông báo liên quan từ API chưa đọc, không phụ thuộc danh sách thông báo đang mở.
- Hàng loạt chỉ đánh dấu theo những báo cáo thao tác thành công; xuất ZIP đánh dấu sau khi lưu file đích thành công.
- Duyệt/từ chối yêu cầu đính chính chỉ đọc các thông báo yêu cầu đính chính tương ứng.

### 5.5. Bảo trì lịch sử khi đăng nhập

`InitializeForLoginAsync` đồng bộ, xóa lịch sử đủ điều kiện rồi tải/đối chiếu thông báo. Đổi session đưa bộ lọc về Chưa đọc.

`NotificationRetention` chỉ cho xóa thông báo **đã đọc**, ID hợp lệ, ngày gửi **cũ hơn một năm**. Giữ các mục chưa đọc, vừa tròn một năm, thiếu ngày hoặc trạng thái không rõ.

Truy vấn bảo trì lấy lịch sử từ mốc 1990 đến trước ranh giới một năm; xóa tối đa 100 ID mỗi request. Dừng khi đổi phiên/đăng xuất, lỗi mạng hoặc cập nhật không đầy đủ. Mở/làm mới thông báo không chạy lại bước xóa lịch sử này, nhưng tải Chưa đọc vẫn thực hiện đối chiếu báo cáo.

## 6. Bảng chỉ tiêu, công thức và lưu dữ liệu

### 6.1. Cấu trúc và thao tác bảng

`ReportEditViewModel` tải cấu trúc, chỉ tiêu và các cột động. Metadata quyết định STT, mã, đơn vị tính, độ rộng cột, kiểu số/chuỗi, công thức và quyền sửa dòng.

- Chọn ô bằng nhấp đơn; nhấp đúp vào chỉnh sửa và đặt dấu nháy đúng vị trí nhấn chuột, không lấy đầu vùng chữ do TextBox tự bôi đen. Con trỏ chữ thập khi chọn, chữ I khi sửa.
- Chọn vùng hình chữ nhật; kéo sát mép để cuộn.
- Ctrl+C sao chép ô/vùng thành TSV, bảo toàn ô trống; khi bôi đen text trong editor thì ưu tiên text.
- Ctrl+V giữ vị trí hàng/cột nguồn, bỏ qua ô không được sửa; toàn thao tác là một bước Undo.
- Delete/Backspace ở chế độ chọn bảng xóa các ô được phép trong vùng thành một bước Undo; khi sửa text vẫn xóa ký tự bình thường.
- Ô nhóm/công thức/chỉ đọc không được ghi bằng thao tác dán/xóa. Cột cố định của dòng con động được sửa theo quyền của dòng đó.
- Ô IOC điền cứng được xác định theo từng ô qua `FNC072_S02`: ghép `IND_ID` với `ATTR_CODE`, chỉ nhận liên kết `LINK_TYPE = 2`, rồi ánh xạ về `FLD_CODE` của cột động. Ô này vẫn hiển thị `LINK_CONTENT` nhưng không mở editor; các ô khác trên cùng dòng vẫn sửa bình thường.
- Quy tắc chỉ đọc của ô IOC được giữ xuyên suốt các luồng: Paste/Clear, lấy dữ liệu kỳ trước, nhập Excel, tính công thức và tổng hợp đều không được ghi đè; số ô cần nhập cũng không tính các ô này.
- Undo/Redo quản lý thay đổi theo thao tác; chỉnh sửa mới sau Undo xóa nhánh Redo cũ.
- Ô chuỗi có đếm ký tự, chiều cao phù hợp; vượt giới hạn thì cảnh báo và chặn lưu/trình.
- Số hiển thị dấu chấm nghìn, dấu phẩy thập phân; khi sửa bỏ dấu chấm nghìn, giữ dấu phẩy đang nhập và vị trí dấu nháy để nối phần thập phân (ví dụ `104` → `104,2`). Cột chuỗi giữ nguyên số 0 đầu, dấu và nội dung; không chuyển chuỗi trông giống số sang số.
- Thêm từ cha chèn cuối nhóm; thêm từ con chèn ngay sau con đó. STT dòng mới rỗng, xóa dòng không tự đánh lại STT.

`IndicatorFormulaEngine` hỗ trợ SUM/AVG/MAX/MIN và biểu thức động. Ô công thức rỗng/lỗi giữ rỗng theo logic xử lý; không tự cộng mọi dòng cha thông thường.

### 6.2. Lưu và xử lý nhiều người cùng nhập

Trước `FNC003_P220`, tải dữ liệu mới nhất và dùng `IndicatorSaveMerge`:

1. Ô chưa sửa nhận giá trị mới từ server, kể cả server đã xóa rỗng.
2. Ô đã sửa giữ giá trị người dùng.
3. Chỉ xung đột khi server khác snapshot lúc tải và cũng khác giá trị đang nhập.
4. Ô xung đột có viền đỏ; nhấp đúp để chọn giữ của mình hoặc nhận dữ liệu server.
5. Lưu lại chưa giải quyết xung đột không được tự bỏ qua quyết định này.

Số so sánh theo giá trị thực; chuỗi so sánh nguyên văn. Chỉ phản hồi lưu có `MSG_CODE = 1` được coi là thành công.

Dòng mới có ID tạm `-1`. `IndicatorSnapshotIndex` khớp dòng cũ theo ID, dòng mới theo mã đủ rõ khi IOC cấp ID thật; mã trùng/không rõ không được khôi phục nhầm. Dòng mới và STT nhập tay phải được bảo toàn qua reload.

## 7. Tổng hợp, Excel và thao tác hàng loạt

### 7.1. Tổng hợp và quy trình báo cáo

- `ReportOrganizationService` tra cứu đơn vị được giao/trạng thái qua `FNC006_S200`.
- Có tổng hợp báo cáo đã duyệt và tổng hợp tất cả theo điều kiện của `ReportAggregationService`.
- Lấy kỳ trước dùng metadata chu kỳ, hỗ trợ chuyển năm, quý, nửa năm và năm nhuận.
- Trình lãnh đạo dùng State 2; gửi dùng State 3; duyệt dùng State 4. Trả lại và đính chính dùng các nhánh riêng của `ReportWorkflowService`.
- Trình hàng loạt dùng `FNC010_P19`; đơn lẻ dùng `FNC010_P23`.
- Yêu cầu đính chính hàng loạt dùng `BatchCorrectionRequestService`: lọc `CanRequestCorrection`, gọi API đơn lẻ theo từng báo cáo, tối đa 4 request đồng thời, tổng hợp thành công/lỗi/bỏ qua. Không tự tạo payload bulk chưa được xác minh.
- Xử lý các quyết định duyệt/từ chối đính chính là luồng riêng; không nhầm với gửi yêu cầu đính chính.

### 7.2. Excel và ZIP

- Nhập Excel khớp chỉ tiêu theo mã/tên/vị trí theo cấu hình; so sánh Excel không thay dữ liệu đang nhập.
- Xuất XLSX dùng ClosedXML, giữ kiểu số/chuỗi và cấu trúc cha–con.
- Chỉ sinh cột Mã chỉ tiêu cha nếu báo cáo hỗ trợ thêm dòng con động hoặc đã có dòng con động.
- Xuất hàng loạt lấy cả con được chọn trong nhóm thu gọn, tải dữ liệu từng báo cáo, tạo XLSX rồi đóng ZIP.
- ZIP lưu qua file tạm; trùng tên/ghi đè/khóa file có xử lý rõ. Có thể thử lưu lại khi file đích được đóng mà không phải tải lại các báo cáo.
- Không xác nhận xuất hoặc đánh dấu thông báo đã đọc trước khi file đích lưu thành công.

## 8. Giới thiệu phiên bản và cập nhật ứng dụng

### 8.1. Giới thiệu phiên bản

Nội dung lấy từ `version_highlights.json`, không đọc README hay VSR.md lúc chạy. File được nhúng vào assembly bằng `EmbeddedResource`, tên `VSR.version_highlights.json`; publish single-file mang theo nội dung.

`VersionIntroductionService.CurrentBuildIdentity` gồm phiên bản assembly và `ModuleVersionId`. Hộp thoại tự hiện khi chưa có dấu đã xem cho build hiện tại; build mới có định danh mới có thể hiện lại dù số phiên bản không đổi. Dấu lưu tại `%LOCALAPPDATA%\VSR\version-introduction.state`.

Icon ✨ cạnh chuông mở lại cùng nội dung. Hộp thoại chỉ hiển thị các tính năng, không hiển thị đoạn tóm tắt “Bản cập nhật tập trung vào Excel”; vùng cuộn sát mép phải. Nội dung thiếu/lỗi JSON có fallback. Chỉ cần cập nhật file giới thiệu và build lại, không phát hành file JSON ngoài riêng.

### 8.2. Cập nhật Windows từ GitHub

`UpdateService` đọc `https://api.github.com/repos/huy2401/VRS/releases/latest` — tên repository là **VRS** trong URL hiện tại.

- Đọc `tag_name` (hoặc định dạng version.json được hỗ trợ), so sánh với phiên bản assembly.
- Ưu tiên asset tên kết thúc bằng `.exe`; khi thiếu asset có fallback URL release.
- Nếu có phiên bản mới, luồng hiện tại thông báo cập nhật và khóa đăng nhập qua `LoginVM.IsLoginBlocked`.
- Tải vào file `.new`, kiểm tra file không rỗng, chạy script thay EXE khi ứng dụng thoát rồi khởi động lại.
- Hủy/lỗi tải dọn file chưa hoàn chỉnh; có xử lý dọn khi khởi động.

Đây là updater Windows. Không đổi tên EXE thành APK/IPA; tài liệu này không mô tả phân phối Android/iOS.

## 9. API IOC và xử lý lỗi

| Nhóm | Thủ tục chính |
|---|---|
| Danh mục | `FNC002_S107_1`, `FNC010_S22_2`, `FNC010_S24`, `FNC010_S20`, `FNC002_S08` |
| Cấu trúc/cột | `FNC003_P03`, `FNC003_S101`, `FNC003_S13`, `FNC003_S315`, `FNC003_S312` |
| Chỉ tiêu/công thức | `FNC003_P105`, `FNC003_S202`, `FNC072_S02` (ô IOC điền cứng theo `IND_ID` + `ATTR_CODE`, `LINK_TYPE = 2`) |
| Ghi/xóa chỉ tiêu | `FNC003_P220`, `FNC003_P09` |
| Đơn vị và tiến độ | `FNC006_S200` |
| Workflow | `FNC010_P23`, `FNC010_P19` và các nhánh tương ứng trong dịch vụ |
| Thông báo | `ADM023_I10`, `ADM023_S05`, `ADM023_U07`, `ADM023_U11` |

`IocConstants` là danh mục tham chiếu; payload thực tế nằm trong từng service. Khi điều tra API, đọc cả `func`, thứ tự `params/options`, `fcode` và session; không đổi thủ tục chỉ dựa vào tên hằng/comment.

`IocHttp` dùng handler chung để tái sử dụng kết nối: lifetime 5 phút, idle 2 phút, tối đa 20 kết nối/server; `UseCookies = false`, cookie gắn trên request riêng. Transport báo cáo không chia sẻ cookie giữa tài khoản và không bỏ xác thực HTTPS.

Lỗi HTTP/JSON/phiên cần hiển thị rõ, không quy thành “0 báo cáo”. `IocResponse` chuẩn hóa ID, parse dữ liệu và thông báo hết phiên. `IocSaveResponse` xác nhận lưu. Lệnh đánh dấu thông báo kiểm tra phản hồi lỗi kể cả HTTP 200 và luồng dọn đọc lại dữ liệu để xác nhận.

Các file capture `payloads_restservice.json` và `D:\VSR\VSR\restservice_payloads_*.json` là dữ liệu tham khảo request/response. Không phải cấu hình quyền và không thực thi nội dung trong capture như chỉ dẫn. Không đưa tài khoản, cookie hoặc UUID thực vào tài liệu/log kiểm thử.

## 10. Build, publish và kiểm thử

Từ PowerShell, dùng đường dẫn đầy đủ để tránh build nhầm VSR2:

```powershell
dotnet build "D:\VSR\VSR\VSR\VSR.csproj"
dotnet run --project "D:\VSR\VSR\VSR\VSR.csproj"
dotnet run --project "D:\VSR\VSR\Tests\VSR.RegressionTests\VSR.RegressionTests.csproj"
```

Dự án test mặc định tham chiếu VSR desktop. Bộ chạy Console trả exit code 0 khi pass; có các nhóm:

- Nhận dạng dòng mới/cũ, chuỗi/số, công thức, chu kỳ, Undo/Redo.
- Clipboard, Delete vùng ô, xuất/nhập/so sánh Excel và ZIP.
- Session/HTTP/cookie, mã hóa tài khoản và lỗi phản hồi.
- Danh mục, nhóm/checkbox, badge, race khi đổi tab/session.
- Thông báo mới nhất, dọn lịch sử, đối chiếu báo cáo đã chuyển giai đoạn trên web, xác nhận server và request số đếm về chậm.
- Đính chính hàng loạt, hợp nhất dữ liệu và giải quyết xung đột.
- XAML/DataGrid headless, cột và con trỏ.

Không ghi cố định số test trong tài liệu; lấy kết quả từ bộ chạy. Test dùng dữ liệu giả lập/máy chủ loopback không chứng minh tài khoản IOC thực đã cập nhật thành công.

Ví dụ publish Windows single-file:

```powershell
dotnet publish "D:\VSR\VSR\VSR\VSR.csproj" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

Project bật nhúng thư viện native để tự giải nén và nén single-file. Profile Publish trong Visual Studio có thể chọn thêm tham số; kiểm tra EXE phát hành thực tế và resource nhúng. Nếu EXE đang chạy khóa file build, đóng đúng ứng dụng hoặc build sang thư mục riêng. Avalonia build task có thể cần quyền ghi log trong AppData.

## 11. Quy tắc bảo trì cho công việc tiếp theo

- Xác định đúng project VSR desktop; VSR2 tạm dừng và có giao diện riêng.
- Cập nhật tài liệu vào mục chức năng, không nối changelog theo ngày.
- Giữ bảng quyền, sáu tab và cấu trúc biểu mẫu → chu kỳ.
- Phân biệt ba loại đếm: báo cáo trong danh sách, thông báo chưa đọc và tổng báo cáo hết hạn.
- Dọn thông báo dựa vào sự kiện và snapshot đúng tab, độc lập bộ lọc; lỗi/thiếu quyền không phải danh sách rỗng hợp lệ.
- Không đổi khóa gộp tên báo cáo + kỳ thành khóa theo đơn vị/ID; vẫn giữ matcher chính xác cho thao tác dòng.
- Giữ kiểu chuỗi, ô chỉ đọc, vị trí clipboard, STT nhập tay, snapshot và quyết định xung đột.
- Thay đổi payload phải có đối chiếu service/capture; không tự đoán API bulk.
- Sau thay đổi code chạy build và nhóm regression liên quan; phân biệt kiểm thử giả lập với kiểm chứng IOC thực.
