# Implementation Plan: Tinh gọn clash XLSX

**Ngày:** 2026-11-26  
**Trạng thái:** Layout năm cột đã triển khai và review/automated verification PASS; Excel acceptance pending. Kế hoạch sáu cột phía dưới chỉ là lịch sử.  
**Spec:** [clash-xlsx-compact-export.md](../specs/clash-xlsx-compact-export.md)

## Overview

Contract hiện hành: `Category A [ID A] | Model A | Category B [ID B] | Model B | Done`. Không export Clash ID; giữ scope/order, metadata, model identity, Excel table/filter/freeze và checkbox encoding. A/B xanh, C/D cam, Done trắng; không banding. Widths 32/36/32/36/10.

Minh đã phê duyệt thay đổi layout và yêu cầu implement. Giữ phạm vi này; không commit/deploy hoặc tự mở Office để nghiệm thu.

## Current approved work — supersedes the six-column tasks below

1. **Writer and tests:** implement exact A–E header/order, category+ID mapping in A/C, model mapping in B/D, Done checkbox in E; omit Clash ID from workbook while retaining snapshot identity. Set requested fills, header fills, neutral black Done header, white Done cells, widths and no-band style. Update worksheet/table/filter/dimension and test ranges to E; assert no ID leakage and all visual properties. Preserve metadata, scope/order, model source identity and file safety.
2. **Manual acceptance plan/evidence:** update the applicable checklist to inspect actual BimGo output, checkbox toggle/save/reopen/sort/filter in Excel only when safely available. Identify rows by model + element pair, never exported Clash ID. Keep status pending until performed; do not claim manual results.
3. **User documentation:** document five columns, color mapping, internal-only Clash ID, Done behavior, and pending Excel acceptance.
4. **Verification:** run relevant App/Core tests and build only as authorized by the parent task; run `git diff --check`. Record actual outcomes only; previous six-column counts remain historical and do not verify this contract.

**Acceptance:** exact five-column A–E layout, styles and widths; no Clash ID or other hidden/exported legacy fields; internal snapshot identity and metadata/scope/order unchanged; automated checks pass; manual Excel acceptance remains pending absent direct evidence. No code deployment, commit, or Office automation.

### Current execution evidence — five-column implementation (2026-11-26)

- GPT-6 Luna implemented writer/tests and docs. Sol reviewed changes, requested explicit checkbox white-fill application, reusable XFs and stronger row-order/cell-address/palette assertions; Luna fixed them and Sol re-reviewed with no outstanding actionable findings.
- Direct body/header styles apply the approved vertical blue/orange fills; an explicitly defined empty custom table style prevents fallback to the previous built-in table theme. Row/column stripes are disabled. Checkbox feature mapping remains unchanged at style index 1, now applied in column E.
- Independent Sol verification: `dotnet test --project tests/BimGo.App.Tests/BimGo.App.Tests.csproj --configuration Release` — **87/87 PASS**, 0 skipped; `dotnet test --project tests/BimGo.Core.Tests/BimGo.Core.Tests.csproj --configuration Release` — **526/526 PASS**, 0 skipped.
- Independent Sol build: `dotnet build src/BimGo.App/BimGo.App.csproj -c Release -p:DeployBimGoLocally=false` — **PASS**, 0 warnings/errors (incremental). Luna's earlier full build reported 109 warnings and 0 errors; the incremental result does not imply those warnings were fixed.
- `git diff --check` — PASS, only LF→CRLF advisory warnings. No commit or deployment performed; installed app is not updated by this build.
- Actual BimGo/Excel visual, toggle/save/reopen/sort/filter acceptance remains **NOT RUN / pending**. Current manual checklist is in the spec and `review-excel-validation.md`; historic six-column checklist below is superseded.

## Historical architecture decisions — superseded six-column contract

1. **Chỉ đổi projection trong writer.** Giữ record/snapshot và luồng `StartClashExcelReport()` hiện có; không sửa Core, schema, UI chọn scope hoặc các exporter khác.
2. **Ghép category + ID lúc viết ô.** Dùng một helper nhỏ dùng chung cho A/B, theo bốn trường hợp dữ liệu thiếu trong spec; ID invariant và ghi dạng text.
3. **Giữ nguyên định danh model.** Qua `GameSession.ClashExcelReport.cs`, label của link hiện là `link.Label + " [" + id + "]"`; khi không resolve được thì dùng ID link. Không bỏ hậu tố instance ID chỉ để rút ngắn cột, không thêm `.rvt`. Đây là chi tiết của giả định model mapping cần duyệt.
4. **Giữ checkbox encoding, chuyển địa chỉ W sang F.** Không thêm thư viện hoặc kiểu checkbox mới; false không phụ thuộc Status.
5. **Đồng bộ toàn bộ cấu trúc sáu cột.** Header, số ô mỗi dòng, dimension, table, autoFilter và độ rộng đều phải kết thúc ở F. Dùng hằng/helper nhỏ nếu cần, không tạo abstraction xuất bảng tổng quát.
6. **Độ rộng khởi điểm:** A = 22, B/C = 32, D/E = 36, F = 10 (đơn vị width của Excel). Giữ table style và freeze header. Chỉ tinh chỉnh width sau khi xem file thật; không cắt dữ liệu, thêm màu/style mới hoặc hứa không cần cuộn ngang với mọi tên model.
7. **Chỉ validate dữ liệu còn xuất.** Giữ text length/escaping cho metadata và A–E, gồm chuỗi ghép hoàn chỉnh; Notes/tọa độ đã bỏ không được cản export. Xóa helper numeric nếu chính thay đổi làm nó không còn dùng, cập nhật comment/error message nhắc Notes không còn đúng; không refactor khác.
8. **Giữ tests xanh theo từng lát.** Task 1 đồng thời migrate tất cả kỳ vọng cũ bị ảnh hưởng; không để task 2 phải sửa một suite đang fail vì cố ý trì hoãn cập nhật tests.

## Historical dependency graph — six-column work

```text
Duyệt spec + plan/tasks → yêu cầu triển khai rõ ràng
    │
    └─ T01: Workbook sáu cột + migrate tests
         ├─ T02: Bổ sung regression biên/an toàn ─┐
         └─ T03: Hướng dẫn người dùng ───────────┤
                                                └─ Checkpoint A: automated + review
                                                     └─ T04: Nghiệm thu BimGo/Excel
                                                          └─ Checkpoint B: tổng kết
```

Không thực hiện T04 bằng hidden Office automation. Nếu môi trường không cho phép nghiệm thu an toàn, ghi pending/blocked thay vì vượt qua điều kiện này.

## Historical task list and completion records — six-column work

### T01 — Xuất workbook sáu cột hoàn chỉnh

**Kết quả:** Hoàn tất; Luna implement, Sol review/verify PASS. Chi tiết tại Execution Evidence.

**Description:** Chuyển writer sang hợp đồng sáu cột, giữ tính năng package hiện có và cập nhật toàn bộ tests cũ phụ thuộc 23 cột. Đây là một lát hoạt động được từ snapshot đến file XLSX, không phải chỉ đổi header.

**Acceptance criteria:**
- [ ] A–F khớp header/nội dung spec; A/B không đảo; category + ID xử lý đủ bốn trường hợp; metadata, scope/order và tên model không đổi.
- [ ] Done nằm ở F, false với mọi Status và giữ đủ feature bags/style/relationships; range/filter/dimension, tableColumns, width, freeze và active sheet đồng bộ sáu cột.
- [ ] Tất cả test hiện có được giữ hoặc thay bằng assertion tương đương cho hợp đồng mới: text safety chuyển từ Notes sang trường còn xuất, bỏ kỳ vọng numeric cells, đổi W→F và range bài 10.000 dòng; không đổi behavior file safety.

**Verification:**
- [ ] `dotnet test --project tests/BimGo.App.Tests/BimGo.App.Tests.csproj --configuration Release`
- [ ] `dotnet build src/BimGo.App/BimGo.App.csproj -c Release -p:DeployBimGoLocally=false`
- [ ] Review XML assertions: headers/table trùng nhau, chỉ A–F, feature bag mapping không bị sửa ngoài địa chỉ ô.

**Dependencies:** Spec và plan/tasks được duyệt; Minh yêu cầu triển khai rõ ràng.

**Files likely touched:**
- `src/BimGo.App/Reports/ClashExcelWriter.cs`
- `tests/BimGo.App.Tests/ClashExcelWriterTests.cs`

**Estimated scope:** Small, 2 files. Bao phủ chính SC-01…04 và một phần SC-05…06.

### T02 — Khóa regression dữ liệu biên và tính an toàn

**Kết quả:** Hoàn tất; Luna bổ sung tests, Sol review/verify PASS. Không cần sửa snapshot hoặc writer thêm.

**Description:** Bổ sung các kiểm thử còn thiếu sau T01, ưu tiên rủi ro ghép chuỗi và giữ chính xác định danh. Kiểm chứng behavior mới, không thay snapshot để làm sạch dữ liệu không xuất.

**Acceptance criteria:**
- [ ] Có assertions cho cả A/B: null/empty category, ID 0, ID lớn hơn 15 chữ số, locale vi-VN, Unicode/control/escape sequences; literal text trong các trường A–E không tạo công thức/hyperlink/external relationship.
- [ ] Kiểm tra chuỗi ghép đúng 32.767 UTF-16 units vẫn xuất được và vượt giới hạn thì fail an toàn; Notes quá dài hoặc X/Y/Z/Distance không hữu hạn không cản workbook sáu cột.
- [ ] Giữ regression metadata quá dài, empty/over-limit row count, cancel trước/trong ghi, locked/read-only/missing destination, atomic overwrite, cleanup đúng temp và scale 10.000 dòng; scope/order/model fallback/snapshot isolation có assertions phù hợp.

**Verification:**
- [ ] `dotnet test --project tests/BimGo.App.Tests/BimGo.App.Tests.csproj --configuration Release`
- [ ] `dotnet test --project tests/BimGo.Core.Tests/BimGo.Core.Tests.csproj --configuration Release`
- [ ] Review dữ liệu sentinel: những giá trị chi tiết đã bỏ không xuất hiện trong XML worksheet/table hoặc sheet mới.

**Dependencies:** T01 đã pass review và checks.

**Files likely touched:**
- `tests/BimGo.App.Tests/ClashExcelWriterTests.cs`
- `tests/BimGo.App.Tests/ClashExcelSnapshotTests.cs` — chỉ thêm assertion nếu suite hiện có chưa bao phủ model fallback/isolation cần thiết.
- `src/BimGo.App/Reports/ClashExcelWriter.cs` — chỉ nếu tests mới phát hiện lỗi thuộc phạm vi.

**Estimated scope:** Medium, tối đa 3 files. Bao phủ SC-02, SC-05…07.

### T03 — Cập nhật hướng dẫn XLSX

**Kết quả:** Hoàn tất; Luna cập nhật, Sol review PASS.

**Description:** Mô tả hợp đồng sáu cột trong hướng dẫn hiện có, không thêm tài liệu tính năng trùng lặp hoặc thay mô tả HTML/XML/JSON.

**Acceptance criteria:**
- [ ] Hướng dẫn liệt kê đúng sáu cột và ví dụ category + ID; nêu category/ID nằm chung ô nên không lọc riêng hai trường.
- [ ] Nêu Done mặc định chưa tích và chỉ dùng trong Excel; giữ yêu cầu Microsoft 365 và ghi nhận nghiệm thu còn pending cho đến khi có bằng chứng.
- [ ] Không hứa model chỉ là tên file: giữ nhãn/link identity hiện tại, không tuyên bố tương tác Excel đã pass.

**Verification:**
- [ ] Đối chiếu nội dung với spec và writer sau T01.
- [ ] `git diff --check`

**Dependencies:** T01; có thể chạy song song với T02 vì không chung file.

**Files likely touched:**
- `docs/clash-detection.md`

**Estimated scope:** Small, 1 file. Hỗ trợ SC-01, SC-03 và SC-05.

## Historical Checkpoint A — six-column code and automated verification

Sau T01–T03:
- [x] GPT-6.1 Sol review diff so với spec, không còn actionable finding; không có lỗi cần gửi lại Luna sau review.
- [x] App build, App/Core tests pass; `git diff --check` pass.
- [x] Không đổi snapshot schema, GameSession export flow, HTML/XML/JSON hoặc dependency.
- [x] SC-01…07 có evidence thực tế, không chỉ checklist được tích theo suy đoán.
- [x] Báo Minh kết quả code và trạng thái môi trường trước nghiệm thu tương tác; không coi automated pass là hoàn tất SC-08.

### Historical T04 — Excel acceptance for the six-column layout

**Description:** Kiểm chứng luồng thật và checkbox trên workbook do bản BimGo đã sửa tạo ra. Test package hoặc workbook spike không thay thế được bước này.

**Acceptance criteria:**
- [ ] Export scope Shown/Selection/Current Test cho kết quả đúng; dữ liệu có host/link và A/B phân biệt được; không thay dữ liệu BimGo.
- [ ] Excel Microsoft 365 mở file nguyên bản không repair, hiển thị đúng sáu cột/freeze/filter; checkbox toggle bằng chuột/Space, save/reopen và sort/filter vẫn gắn với đúng Clash ID.
- [ ] Ghi version/build, workbook thử, thao tác và kết quả pass/fail/pending; nếu blocked thì SC-08 còn mở, không tự sửa Office hoặc thay encoding để né nghiệm thu.

**Verification:**
- [ ] `dotnet run --project src/BimGo.App/BimGo.App.csproj --configuration Release -p:DeployBimGoLocally=false`
- [ ] Checklist thủ công: xuất file riêng, mở nguyên bản, tick một số Clash ID đã ghi lại, sort/filter, save/reopen, đối chiếu trạng thái theo Clash ID.
- [ ] `git diff --check` sau khi ghi evidence.

**Dependencies:** Checkpoint A; có model/test data và môi trường BimGo/Excel an toàn. Cần Minh tham gia nếu agent không thao tác/quan sát được desktop.

**Files likely touched:**
- `docs/plans/review-excel-validation.md` — thêm section bằng chứng mới, giữ lịch sử cũ.
- `docs/plans/clash-xlsx-compact-export.md` — cập nhật trạng thái/checklist thực tế.
- `docs/specs/clash-xlsx-compact-export.md` — cập nhật success criteria theo bằng chứng.
- `docs/clash-detection.md` — chỉ cập nhật câu pending nếu nghiệm thu thật sự pass.

**Estimated scope:** Medium, tối đa 4 docs; không sửa code trong task nghiệm thu. Nếu phát hiện lỗi, quay lại task code liên quan, review và kiểm chứng lại.

## Historical execution evidence — superseded six-column implementation (2026-11-26)

- **T01:** GPT-6 Luna triển khai writer + migrate tests; GPT-6.1 Sol review diff không có actionable finding. Header, mapping A/B, range/filter/dimension A–F và checkbox F giữ đúng spec; atomic file safety không đổi.
- **T03:** GPT-6 Luna cập nhật hướng dẫn; Sol review đúng hợp đồng sáu cột, same-cell filtering caveat và model link identity; vẫn giữ thông báo nghiệm thu Excel pending.
- **Independent build (Sol):** `dotnet build src/BimGo.App/BimGo.App.csproj -c Release -p:DeployBimGoLocally=false` — PASS, 0 warnings / 0 errors (incremental build).
- **Diff check (Sol):** `git diff --check` — PASS; chỉ có Git LF→CRLF advisory, không có whitespace errors.
- **T02:** Luna bổ sung boundary tests cho chuỗi ghép, missing data, literal text A–E, ID lớn, sentinel dữ liệu bị bỏ và giới hạn số dòng. Sol review toàn bộ diff không còn actionable findings.
- **Independent tests (Sol):** `dotnet test --project tests/BimGo.App.Tests/BimGo.App.Tests.csproj --configuration Release` — PASS **87/87**, 0 skipped; `dotnet test --project tests/BimGo.Core.Tests/BimGo.Core.Tests.csproj --configuration Release` — PASS **526/526**, 0 skipped.
- **T04 / SC-08:** NOT RUN / pending supervised desktop acceptance; đã ghi trạng thái và version Excel đọc từ file trong `docs/plans/review-excel-validation.md`. Không launch BimGo/Excel, không COM/config changes/deploy.

## Historical Checkpoint B — six-column summary

- [x] T01…T03 hoàn tất, automated checks pass và không còn review findings.
- [x] SC-08 được ghi đúng là pending cùng bằng chứng; chưa hoàn tất nghiệm thu.
- [ ] Minh nhận danh sách file thay đổi, kết quả checks và những mục manual chưa chạy.
- [x] Không commit, deploy hoặc sửa Office settings khi chưa được yêu cầu riêng.

## Delegation và quyền triển khai

- Bước lập plan không sửa code; sau phê duyệt, T01 được giao GPT-6 Luna và GPT-6.1 Sol review. T02/T03 chạy song song với ownership file tách biệt.
- Khi Minh duyệt phạm vi và yêu cầu implement: tra model ID chính xác cho `gpt-6-luna`, giao Luna triển khai; GPT-6.1 Sol hiện tại review độc lập và chạy/kiểm chứng checks.
- T01 → T02 bắt buộc tuần tự vì cùng writer/tests. T02 và T03 có thể giao Luna agents song song với ownership file tách biệt. T04 chỉ chạy sau Checkpoint A.
- Mỗi lát: Luna implement/test → Sol review/verify → findings có thể hành động gửi Luna sửa → Sol review lại, lặp đến khi không còn findings và checks liên quan pass.
- Nếu model bắt buộc không khả dụng, báo Minh và hỏi trước khi thay thế. Plan approval không tự cho phép triển khai.

## Historical Risks and Mitigations — six-column implementation

| Risk | Impact | Mitigation |
|---|---|---|
| Đổi header nhưng sót W/range 23 cột | High | T01 assert dimension/table/filter/cell addresses/header và 10.000 dòng cùng kết thúc ở F |
| Mất chữ số ID hoặc đảo A/B | High | Literal text, invariant formatting, test long.MaxValue và fixture A/B khác nhau |
| Chuỗi ghép vượt giới hạn ô | Medium | Validate sau ghép, tests sát ngưỡng, giữ file đích khi lỗi |
| Bỏ Notes khiến mất coverage escaping | High | Migrate test sang category/model/Clash ID ngay T01, bổ sung T02 |
| Model link dài vì chứa instance ID | Medium | Giữ định danh, width 36; muốn bỏ ID phải duyệt đổi spec trước |
| Checkbox XML pass nhưng Excel không hoạt động | High | Giữ encoding; T04 kiểm tra file sản phẩm, không claim pass trước evidence |
| Excel có startup add-in hoặc không quan sát được tương tác | High | Không tự chạy COM hoặc đổi settings; nghiệm thu có giám sát hoặc báo blocked |
| Refactor snapshot kéo rộng phạm vi | Medium | Giữ snapshot/API, tập trung writer + tests |

## Historical Open Questions / Approval — six-column implementation

1. Đã duyệt giả định spec, gồm giữ Metadata và model link dạng `label [instance ID]`.
2. The former six-column width 22 / 32 / 32 / 36 / 36 / 10 is superseded. Current approved widths are 32 / 36 / 32 / 36 / 10 for `Category A [ID A] | Model A | Category B [ID B] | Model B | Done`.
3. Nghiệm thu Excel sẽ do Minh thao tác có giám sát hay có môi trường desktop an toàn cho agent? Không cần chặn T01…T03 nếu T04 chưa sẵn sàng, nhưng không được đánh dấu nghiệm thu hoàn tất.

Yêu cầu triển khai rõ ràng đã nhận; T04 vẫn không được đánh dấu pass nếu chưa có nghiệm thu thực tế.
