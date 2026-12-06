# SAPI-08 — Reusable Lookup Infrastructure

| Thuộc tính | Giá trị |
| --- | --- |
| Ngày lập | 2026-12-06 (Asia/Bangkok) |
| Quyết định | [ADR-004](../decisions/ADR-004-reusable-lookup-api.md) — đã được chủ dự án chấp thuận về hướng |
| Trạng thái implementation | NOT_STARTED; toàn bộ acceptance NOT_VERIFIED |
| Phụ thuộc | SAPI-02C Warehouse lookup, SAPI-03 CRUD/SDK, SAPI-06A operation capabilities, SAPI-07A Admin Role read — đã có trên main |
| Phạm vi | Một increment, một PR code độc lập từ main mới nhất sau khi tài liệu đã được tích hợp |
| Contract | [Lookup API](../contracts/lookup-api.md) |
| Acceptance | [ACC-RLOOK-001..013](../verification/reusable-lookups-acceptance.md) |
| Plan bàn giao Codex | [Implementation plan](../superpowers/plans/2026-12-06-sapi-08-reusable-lookups.md) |

## Mục tiêu

Đưa công việc lặp lại của các endpoint lookup vào một component nhỏ có thể tái sử dụng, dựa trên Row metadata/handlers của Serenity nhưng bảo vệ được bearer, permission, record scope và contract typed của client độc lập.

**Kết quả phải chứng minh trên hai module thực sự khác nhau:**

- **Warehouse:** refactor nội bộ vào hạ tầng dùng chung **không làm đổi** `POST /api/v1/Warehouse/Lookup` hoặc bất cứ assertion đã đóng của SAPI-02C. Phải dùng cùng `WarehouseListHandler` hoặc cơ chế tương đương chứng minh scope.
- **Administration Role:** thêm `POST /api/v1/Administration/Role/Lookup`, chỉ trả ID/nhãn của Role, được bảo vệ bằng `administration.read` + `Administration:Security` và giới hạn hiện hành. Đây là proof thứ hai, không phải mở tất cả `[LookupScript]`.

## Phạm vi bắt buộc

| Workstream | Sản phẩm bàn giao | Gate |
| --- | --- | --- |
| Contract/architecture | Tập request/response typed, explicit lookup registrations, không wildcard-route exposure | ADR + schema/API inspection |
| Common core | Normalization/validation/paging + adapter interface tối thiểu + test logic | Không duplicate logic ở hai lookup; không thêm DAL mới |
| Warehouse parity | Giữ DTO, operationId, semantics search/default/max/sort/headers/auth/scope | Golden HTTP regression + SQL A/B/A |
| Admin Role proof | RoleId int32/RoleName string, tìm kiếm và phân trang ổn định, admin bearer/scope/permission | HTTP integration + không lộ field khác |
| Security boundary | Closed DynJS/DynamicData, không cookie-only; quyền thay đổi có hiệu lực trên request mới | Endpoint inventory, revocation, denied cases |
| OpenAPI + SDK | Additive operation `AdminRoleLookup`; cập nhật operation capabilities, TypeScript/.NET SDK, ví dụ client | Generator/contract comparator + SDK tests |
| Evidence/handoff | SQL/test-server + client probes + compatibility matrix, closeout theo HEAD | Không đánh dấu CLOSED khi thiếu run cần thiết |

## API contract tóm tắt

- Warehouse unchanged: `POST /api/v1/Warehouse/Lookup` — `WarehouseLookupRequest` => `WarehouseLookupResponse`.
- Role new: `POST /api/v1/Administration/Role/Lookup` — `AdminRoleLookupRequest` => `AdminRoleLookupResponse`, mỗi entity có `RoleId` và `RoleName`.
- Input Role: `Search?`, `Skip?`, `Take?`. Trim search; tìm trong RoleName; mặc định 50 khi `Take = 0`/null/vắng, trần 200; `Skip > int.MaxValue - 201` trả `400` theo reader Administration; `More` phản ánh trang sau; thứ tự RoleName/RoleId ổn định. Tối đa 100 UTF-16 code units như Warehouse; không nhận sort, criteria, field selection hoặc arbitrary SQL. Role lookup phải đặt SQL command timeout 5 giây tường minh, không giả định reader đã đặt.
- Lookup response trả `Cache-Control: no-store` và API error boundary đang có. Body không chứa cột nội bộ hoặc password/permission grants.
- Role lookup chỉ hiện khi Administration API đã được cấu hình trong host profile thích hợp; không mở `Role` cho client chỉ có Warehouse scope.

Chi tiết edge cases được chốt trong [contract](../contracts/lookup-api.md); nếu phát hiện giới hạn kỹ thuật trong source pin, ghi trade-off và điều chỉnh contract **trước** khi phát hành, không sửa tùy tiện Warehouse v1 để ép đồng nhất.

## Definition of Done

1. Tồn tại một cơ chế reusable thực sự (không chỉ đổi tên 2 endpoint) với API registry/adapter được mô tả và một ví dụ bổ sung lookup thứ ba trong tài liệu hướng dẫn, không cần thêm lookup thứ ba vào runtime.
2. Các hành vi quan sát được của Warehouse giữ nguyên trên chính SHA đề nghị merge; không sửa public Warehouse schema, defaults, operationId, status hay headers.
3. Role lookup dùng lại core, có request/response typed, payload nhỏ, stable sort và quyền admin đầy đủ.
4. Request replay theo hai caller A/B/A, permission removal và token/session revoke chứng minh fresh authorization trên cùng token, không rò phạm vi khi gọi lại/có cache.
5. OpenAPI artifact được **xuất từ host chạy thật**, cập nhật transition manifest theo công cụ hiện có, sinh lại TS/C# SDK bằng tool của repo; client compile/test và gọi endpoint mới; operation trong `/me` khớp endpoint.
6. `/DynamicData/*` và `/DynJS.axd/*` tiếp tục 404 trong profile mà trước đó đã đóng; endpoint inventory không xuất route lạ.
7. Không đổi authentication/lifecycle, database migrations hoặc Serenity package pins nếu không có lý do và proof riêng. 0 patch core, không thêm phụ thuộc Pro.
8. Reviewer nhận đủ source final SHA, log/test receipts, compatibility diff, host/profile/version và limitations. Evidence có nhãn LOCAL_VERIFIED/CI_VERIFIED riêng; không gộp skip thành PASS.

## Trình tự PR

**Một PR code SAPI-08** base từ HEAD main sau khi docs PR được merge. Trong PR có thể commit theo workstream nhưng không triển khai ngoài phạm vi. Thực hiện red/green tests → reusable core → Warehouse parity → Role adapter → OpenAPI/SDK/probes → full verification → review/closeout. Không merge tự động.

## Rủi ro chủ yếu và cách kiểm soát

- **Tự mở nhầm lookup nhạy cảm:** chỉ explicit registration + endpoint inventory; `[LookupScript]` trên `UserRow` không tự tạo API.
- **Record-scope bypass:** Warehouse vẫn đi qua handler và `WarehouseReadScope`; SQL A/B/A, no-store và denied proof.
- **Lookup script cache:** không dùng `DynamicScriptManager` cho user-scoped response; nếu có tối ưu sau này phải chứng minh cache key + invalidation.
- **Sai contract khi generic hóa:** giữ public DTO legacy, typed Role DTO, so golden snapshot và OpenAPI comparator.
- **Overengineering:** scope chỉ là hai lookup có thật; không thêm generic query DSL, reflection router, plugin framework.

## Hướng dẫn mở rộng sau SAPI-08

Đối với một module có `Row` mới: khai báo ID/Text dựa trên Serenity metadata, chọn search fields/projection/permissions, cung cấp adapter đến read handler có scope, đăng ký explicit route + operationId + schema, sinh SDK và thêm A/B authorization/negative-field tests. **Không** chỉ gắn `[LookupScript]` rồi xem lookup đã public. Batch selected-ID resolution, tree/parent lookup, lookup đa điều kiện được để thành yêu cầu kế tiếp khi có client thật.
