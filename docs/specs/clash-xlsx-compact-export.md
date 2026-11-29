# Spec: Tinh gọn báo cáo clash XLSX

**Ngày:** 2026-11-26  
**Trạng thái:** Layout năm cột đã triển khai, Sol review và automated verification PASS ngày 2026-11-26. Nghiệm thu BimGo/Excel còn pending.  
**Phạm vi:** Thay bảng dữ liệu clash trong file XLSX bằng 5 cột có màu theo nhóm A/B. Không thay đổi các định dạng báo cáo khác.

## Assumptions — cần duyệt cùng spec

1. Giữ hai sheet `Metadata` và `Clashes`; yêu cầu tinh gọn áp dụng cho bảng `Clashes`, không phải xóa metadata.
2. Giữ nguyên lựa chọn phạm vi export, thứ tự và số lượng clash; không gom nhóm, loại trùng hoặc đảo A/B.
3. Header dùng nguyên văn như bảng bên dưới. `[ID A]` và `[ID B]` là nhãn; trong dữ liệu category và ID thật nằm chung một ô.
4. Giữ cách xác định tên model hiện có: item trong host dùng tên host; item liên kết dùng nhãn link đã resolve, fallback về giá trị link hiện có. Không tự thêm đuôi `.rvt`, cắt đường dẫn hoặc suy đoán tên model mới.
5. Khi thiếu dữ liệu, dùng quy tắc ô trống bên dưới, không tạo ID/model giả.

## Objective

Giúp BIM coordinator và người sửa model đọc nhanh danh sách clash, xác định hai đối tượng liên quan và đánh dấu đã xử lý trong Excel. Thành công là bảng có đúng năm cột, không xuất Clash ID, giữ định danh category/element/model và checkbox Done độc lập với BimGo.

### Hợp đồng đầu ra

Mỗi dòng dữ liệu tương ứng đúng một clash, theo thứ tự cột cố định:

| Cột | Header chính xác | Nội dung |
|---|---|---|
| A | `Category A [ID A]` | Category của item A và ID trong ngoặc vuông |
| B | `Model A` | Model nguồn của item A |
| C | `Category B [ID B]` | Category của item B và ID trong ngoặc vuông |
| D | `Model B` | Model nguồn của item B |
| E | `Done` | Checkbox trong ô, mặc định chưa tích |

Ví dụ hiển thị (ký hiệu ☐ chỉ minh họa, không phải giá trị ghi vào file):

| Category A [ID A] | Model A | Category B [ID B] | Model B | Done |
|---|---|---|---|---|
| Walls [123456] | Architecture.rvt | Pipes [789012] | MEP.rvt | ☐ |

### Quy tắc category + ID

- Có cả hai: `Walls [123456]`, đúng một dấu cách trước `[`.
- Có category, thiếu ID: `Walls`.
- Thiếu category, có ID: `[123456]`.
- Thiếu cả hai: ô trống.
- Giữ quy ước hiện tại: ID bằng `0` biểu thị thiếu ID, không xuất `[0]`.
- Chuyển ID sang chuỗi bằng invariant culture; không phân tách hàng nghìn, không scientific notation, không mất độ chính xác với ID lớn hơn 15 chữ số.
- Giữ nguyên nội dung category và model, bao gồm Unicode; không tự rút gọn hoặc dịch tên.

### Done và khả năng đọc

- Done là checkbox trong ô theo encoding XLSX hiện có, không thay bằng ký tự ☐/☑, công thức, macro hoặc Boolean không có checkbox formatting.
- Tất cả Done mặc định false, kể cả clash có Status là Resolved/Approved.
- Thao tác Done chỉ tồn tại trong workbook; không cập nhật trạng thái, ghi chú hay dữ liệu BimGo.
- Giữ Excel table, bộ lọc và cố định hàng tiêu đề; không dùng hàng banding.
- Tô dọc hai cột A/B màu xanh nhạt `#DCEAF7`, hai cột C/D màu cam nhạt `#FCE4CC`; header dùng màu đậm tương ứng `#BDD7EE` và `#F8CBAD`. Header Done nền trung tính, chữ đen; ô Done nền trắng.
- Độ rộng A–E lần lượt là 32 / 36 / 32 / 36 / 10; không cắt bỏ dữ liệu để vừa cột.
- Sheet `Clashes` vẫn là sheet được chọn khi mở workbook.

### Dữ liệu bỏ khỏi bảng

Không xuất Clash ID, Test, Group, Status, Assigned To, Notes, Family Type, Level, Grid, X/Y/Z, Distance, Crossing hoặc các cột ID/category riêng lẻ. Clash ID chỉ giữ nội bộ trong snapshot và không có trong workbook. Không chuyển các trường này sang cột ẩn hay sheet chi tiết mới. Giữ metadata hiện có và thông báo Done/compatibility; metadata không bổ sung dữ liệu chi tiết từng clash.

## Tech Stack

- C#, `LangVersion=latest`, .NET `net8.0-windows`; ứng dụng x64.
- Writer hiện tại dùng BCL: `ZipArchive`, `XmlWriter`, LINQ to XML; không cần Excel để tạo file.
- Tests: `MSTest.Sdk/4.4.1`; App tests source-link writer/snapshot và tham chiếu Core, không cần khởi động viewer hoặc Revit.
- Nghiệm thu tương tác: Excel for Microsoft 365 trên Windows 11, ghi lại version/build thực tế.
- Không thêm dependency hay Office COM automation.

## Commands

Chạy từ root repository bằng PowerShell; đây là lệnh kiểm chứng khi triển khai, không phải kết quả đã chạy ở bước tạo spec.

```powershell
# Build ứng dụng, không deploy local
dotnet build src/BimGo.App/BimGo.App.csproj -c Release -p:DeployBimGoLocally=false

# Chạy toàn bộ App tests, bao gồm writer và snapshot
dotnet test --project tests/BimGo.App.Tests/BimGo.App.Tests.csproj --configuration Release

# Regression Core
dotnet test --project tests/BimGo.Core.Tests/BimGo.Core.Tests.csproj --configuration Release

# Kiểm tra whitespace của diff
git diff --check

# Khởi động app để nghiệm thu export thủ công; không deploy
dotnet run --project src/BimGo.App/BimGo.App.csproj --configuration Release -p:DeployBimGoLocally=false
```

Không có lint riêng bắt buộc cho task này. Không chạy build/deploy Revit để kiểm chứng thay đổi writer.

## Project Structure

| Đường dẫn | Vai trò |
|---|---|
| `src/BimGo.App/Reports/ClashExcelWriter.cs` | Header, ánh xạ ô, table/filter range, độ rộng cột, checkbox và xuất file an toàn |
| `src/BimGo.App/Reports/ClashExcelSnapshot.cs` | Snapshot dữ liệu report, nguồn category/ID/model |
| `src/BimGo.App/Game/Clashes/GameSession.ClashExcelReport.cs` | Tích hợp export và scope hiện có; giữ hành vi |
| `tests/BimGo.App.Tests/ClashExcelWriterTests.cs` | Kiểm chứng package XLSX và file safety |
| `tests/BimGo.App.Tests/ClashExcelSnapshotTests.cs` | Kiểm chứng scope/order và dữ liệu model/item |
| `docs/clash-detection.md` | Hướng dẫn người dùng về XLSX |
| `docs/plans/review-excel-validation.md` | Bằng chứng và giới hạn nghiệm thu Excel hiện có |
| `docs/specs/clash-xlsx-compact-export.md` | Spec của thay đổi này |

Không bắt buộc thu gọn schema snapshot nội bộ chỉ để thu gọn bảng xuất; tránh refactor ngoài phạm vi.

## Code Style

Theo namespace, indentation 4 spaces, PascalCase cho type/method, và cách dùng helper XML hiện tại. Ví dụ code có thật trong writer:

```csharp
private static XElement BooleanCell(string address, bool value, bool checkbox = false) => new(S + "c", new XAttribute("r", address),
    new XAttribute("t", "b"), checkbox ? new XAttribute("s", "1") : null, new XElement(S + "v", value ? "1" : "0"));
```

Giữ escaping/text safety và checkbox encoding hiện có. Chỉ xóa helper/import nếu chính thay đổi này làm chúng không còn được dùng; không dọn code liền kề.

## Testing Strategy

### Automated — MSTest và kiểm tra XML/package

- Header worksheet và table trùng chính xác năm nhãn; mỗi dòng chỉ có năm ô A–E, không có cột ẩn chứa dữ liệu cũ.
- Dimension, table range và autoFilter đều là `A1:E{N+1}`; số tableColumns là 5.
- Kiểm tra giá trị A/B không bị đảo, định dạng category + ID, các tổ hợp thiếu dữ liệu, ID lớn, locale `vi-VN`, Unicode và ký tự XML đặc biệt.
- Cột A–D là literal text: chuỗi bắt đầu bằng `=`, `+`, `-`, `@` không biến thành công thức; không tạo hyperlink hoặc external relationship.
- Done tại `E2` trở đi là Boolean false có checkbox style; feature bags, relationship và content type giữ nguyên mapping hợp lệ.
- Kiểm tra màu thân cột A/B `#DCEAF7`, C/D `#FCE4CC`, header A/B `#BDD7EE`, C/D `#F8CBAD`, Done header trung tính chữ đen, thân Done trắng, không banding và widths `32/36/32/36/10`.
- Giữ test scope/order, host/link model và snapshot không đổi khi document bị sửa sau capture.
- Di chuyển kiểm thử text escaping/độ dài hiện đang dùng Notes sang trường còn được xuất. Kiểm tra giới hạn 32.767 UTF-16 units trên chuỗi category + ID sau khi ghép, không chỉ trên từng thành phần.
- Những trường đã bỏ như Notes hoặc tọa độ không được làm export thất bại chỉ vì chúng quá dài hoặc không hữu hạn. Thay test kỳ vọng xuất các trường này bằng test chứng minh chúng không ảnh hưởng đến workbook rút gọn; không xóa bảo vệ cho dữ liệu còn xuất.
- Giữ regression: ghi đè an toàn, lỗi/hủy không thay file đích, dọn đúng temp file do writer tạo, empty scope và giới hạn số dòng hiện có. Giữ bài kiểm tra scale hiện có, cập nhật kỳ vọng số cột.
- Không đặt chỉ tiêu coverage phần trăm mới; tất cả hành vi thay đổi ở trên phải có assertion.

### Manual — BimGo và Excel

1. Export từ các scope đang hỗ trợ: Shown, Selection, Current Test; đối chiếu số dòng/thứ tự và model A/B.
2. Mở workbook nguyên bản bằng Excel đích: không hiện repair warning, sheet Clashes được chọn, bảng năm cột đúng thứ tự và tiêu đề được freeze.
3. Tích/bỏ tích Done bằng chuột hoặc Space, lưu rồi đóng/mở lại; trạng thái vẫn đúng.
4. Sort/filter theo model/category, xác nhận Done luôn đi cùng đúng cặp model + element (category/ID) đã ghi nhận trước thao tác; Clash ID không được export và không dùng làm dấu đối chiếu. Lưu/mở lại và kiểm tra tiếp.
5. Xác nhận dữ liệu BimGo không bị thay đổi bởi export hoặc thao tác checklist.

Package tests không thay thế nghiệm thu tương tác. Theo ghi nhận hiện có, nghiệm thu checkbox trong Excel vẫn pending; không tự đánh dấu pass. Nếu không có môi trường an toàn để thử, ghi rõ phần code đã kiểm chứng và phần manual còn blocked, kèm Excel build nếu biết. Không tự khởi động Excel COM hoặc thay cấu hình Office để vượt blocker.

## Boundaries

### Always

- Giữ đúng thứ tự năm cột, scope/order và nguồn định danh hiện có; Clash ID chỉ nội bộ.
- Giữ atomic publication, cancellation, escaping và độ chính xác ID.
- Cập nhật test/hướng dẫn liên quan, chạy các checks và ghi đúng kết quả thực tế.
- Chờ Minh duyệt spec trước giai đoạn plan; chờ yêu cầu triển khai rõ ràng trước khi sửa code.

### Ask first

- Xóa/đổi sheet Metadata, đổi header hoặc quy tắc dữ liệu thiếu nêu trong draft.
- Thay nguồn tên model, thêm tùy chọn export, dependency hoặc thay checkbox encoding.
- Đổi schema lưu trữ, CI, cấu hình Office hoặc deploy ứng dụng.

### Never

- Thay đổi HTML/XML/JSON, thuật toán clash hoặc trạng thái review để đáp ứng thay đổi XLSX này.
- Đồng bộ Done về BimGo, thêm import workbook, macro, ActiveX hoặc floating checkbox.
- Giữ dữ liệu chi tiết đã bỏ trong cột ẩn/sheet mới; cắt ngắn âm thầm category/model/ID.
- Claim checkbox hoạt động trong Excel chỉ dựa vào XML tests.
- Commit hoặc ghi đè thay đổi không thuộc task khi chưa được yêu cầu.

## Success Criteria

- [x] SC-01: `Clashes` có đúng năm cột theo hợp đồng; Clash ID chỉ nội bộ và không còn dữ liệu chi tiết cũ trong bảng.
- [x] SC-02: Category + ID được ghép đúng cho cả A/B, gồm missing data, Unicode và ID lớn; model dùng mapping hiện có.
- [x] SC-03: Done ở cột E, mặc định chưa tích, nền trắng, độc lập với Status và có đủ cấu trúc checkbox hiện có.
- [x] SC-04: Table/filter/dimension kết thúc ở E; giữ freeze header/sheet selection; màu, no-banding và độ rộng đúng contract (XML assertions; visual acceptance vẫn pending).
- [x] SC-05: Scope, thứ tự/số dòng, metadata và các định dạng báo cáo khác không đổi; Clash ID không export (source review và automated tests).
- [x] SC-06: Literal text, giới hạn ô, cancellation, atomic replacement và temp cleanup được regression test; dữ liệu đã bỏ không cản export.
- [x] SC-07: App build, App tests 87/87, Core tests 526/526 và diff check pass trong lượt triển khai năm cột; xem current execution evidence trong plan.
- [ ] SC-08: Workbook từ BimGo qua nghiệm thu Excel mở/toggle/save/reopen/sort/filter; có bằng chứng và version/build. Chưa thử thì để pending, không coi là hoàn tất nghiệm thu.

## Not Doing

- Không thêm trình chọn cột, preset hoặc hai chế độ compact/full — chỉ một bảng tinh gọn.
- Không chia sheet theo model hoặc tạo dashboard — không cần để nhận diện cặp clash.
- Không xuất Clash ID; đối chiếu thủ công bằng cặp model + element (category/ID). Không lọc category và ID độc lập trong cùng ô.
- Không thêm thumbnail, tọa độ, ghi chú, người phụ trách hay trạng thái — ngoài năm cột đã chốt.
- Không sửa thiết kế checkbox hay refactor snapshot chỉ để làm sạch code.
- Không triển khai code, commit hoặc deploy trong bước tạo spec.

## Open Questions / Approval

- Minh đã duyệt các giả định cùng plan và yêu cầu triển khai: “tôi duyệt, triển khai code đi”.
- Quyết định mới nhất thay thế layout sáu cột: `Category A [ID A] | Model A | Category B [ID B] | Model B | Done`; widths 32 / 36 / 32 / 36 / 10, màu theo hợp đồng. Clash ID chỉ nội bộ; giữ mapping model hiện có, gồm link instance ID.
- Nghiệm thu tương tác BimGo/Excel vẫn cần môi trường desktop an toàn và bằng chứng riêng; không suy ra từ package tests.
