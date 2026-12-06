# Lookup API contract — SAPI-08 (đề xuất bổ sung v1)

**Trạng thái:** design ACCEPTED, runtime NOT_VERIFIED. Đây là đặc tả để triển khai, **không** phải xác nhận operation mới đã tồn tại. [ADR](../decisions/ADR-004-reusable-lookup-api.md) · [Roadmap](../roadmap/reusable-lookups.md) · [Host contract hiện hữu](api-contract.md).

## 1. Bề mặt HTTP

| Method + path | OperationId | DTO | Quyền |
| --- | --- | --- | --- |
| `POST /api/v1/Warehouse/Lookup` | `WarehouseLookup` (HIỆN CÓ, PHẢI GIỮ) | `WarehouseLookupRequest` / `WarehouseLookupResponse` | `warehouse.read` + `Warehouse:Read` + record scope |
| `POST /api/v1/Administration/Role/Lookup` | `AdminRoleLookup` (MỚI) | `AdminRoleLookupRequest` / `AdminRoleLookupResponse` | `administration.read` + `Administration:Security` |

Cả hai nhận JSON UTF-8 với PascalCase; các field lạ không được đưa vào query. Bearer access token hợp lệ là bắt buộc; cookie login không phải credential thay thế. Không mở `GET /DynamicData/*` hoặc `GET /DynJS.axd/*`; không có endpoint truyền dynamic Row/class/key trên URL.

Warehouse binding hiện hữu được bảo toàn; không đổi schema hay operationId để đồng nhất hóa tên ID với Role.

## 2. Request tìm kiếm / phân trang

```json
{
  "Search": "Kho",
  "Skip": 0,
  "Take": 20
}
```

| Field | Contract |
| --- | --- |
| `Search` | Optional nullable string; trim trước khi search; không có, null hoặc whitespace => không giới hạn theo chuỗi. Độ dài tối đa 100 UTF-16 code units theo xử lý .NET hiện hành; vượt => 400. Warehouse tìm Code hoặc Name, Role tìm RoleName; so khớp theo SQL collation đã cấu hình. |
| `Skip` | Optional int32, mặc định 0; âm => `400`. **Warehouse** giữ hành vi hiện có: `int.MaxValue` trả trang rỗng hữu hạn. **Role mới** dùng guard của `AdministrationReader`: `Skip > int.MaxValue - 201` trả `400 InvalidRequest` *trước khi query*, không âm thầm ép về offset khác. Giới hạn Role này phải được ghi trong OpenAPI và kiểm bằng HTTP. |
| `Take` | Optional int32, mặc định 50 khi thiếu/null/0; tối đa thực thi 200; giá trị >200 bị giới hạn còn 200; âm => `400`. Role Lookup **phải normalize trước khi** chuyển đến `AdministrationReader.ListRolesAsync`: `AdminRequestLimits.Page` của AdminRoleList hiện từ chối `Take = 0` hoặc `Take > 200`. Không thay đổi contract của AdminRoleList. |

Không nhận từ client: `Sort`, `Criteria`, `EqualityFilter`, `IncludeColumns`, `ExcludeColumns`, `IsActive`, `IncludeDeleted`, tenant/owner fields hay tên trường SQL. Request body của Warehouse giữ giới hạn cấu hình mặc định 16 KiB; Role theo `AdminJsonRequest` 64 KiB. HTTP status/body-error từ middleware hiện có tiếp tục áp dụng.

## 3. Response

### Warehouse — KHÔNG THAY ĐỔI

```json
{
  "Entities": [
    { "WarehouseId": "00000000-0000-4000-8000-000000000001", "Name": "Synthetic Warehouse" }
  ],
  "Skip": 0,
  "Take": 20,
  "More": false
}
```

### Administration Role — MỚI

Ví dụ synthetic minh họa hình dạng response, không phải kết quả SQL chạy thật:

```json
{
  "Entities": [
    { "RoleId": 12, "RoleName": "Điều phối" }
  ],
  "Skip": 0,
  "Take": 20,
  "More": false
}
```

`Entities` là array (có thể rỗng), `Skip`/`Take` là giá trị hiệu lực, `More` true khi còn item ở trang kế tiếp. Không thêm `TotalCount` hoặc server-internal fields vào các response. Warehouse sắp `Name ASC, WarehouseId ASC`; Role sắp `RoleName ASC, RoleId ASC`. Page liên tiếp có cùng snapshot dữ liệu phải không trùng/bỏ item; kiểm tie-break thực tế bằng các Warehouse trùng `Name` (RoleName có unique index); không hứa snapshot isolation giữa các request khi có concurrent writes.

`RoleLookup` chỉ chiếu `RoleId` int32 dương và `RoleName` string. Không trả `Version`, UserRow, RolePermission, audit, password, email, nested data hay metadata script; không tự đưa mọi `[LookupInclude]` vào response. `WarehouseLookup` tiếp tục chỉ có `WarehouseId` UUID và `Name` string.

## 4. Auth, cache, errors

- Thiếu/invalid/expired/revoked bearer => `401`. Đã xác thực nhưng thiếu client scope/Serenity permission => `403`. Scope có trong JWT nhưng quyền vừa thu hồi vẫn => `403` trên request mới; `/me` quảng bá operation phải phản ánh cùng điều kiện.
- Caller A và B có Warehouse read giống nhau nhưng owner scope khác nhau không được thấy record của nhau, kể cả warm path A/B/A hoặc search/filter page tiếp theo. Với admin Role, kiểm quyền theo current caller/client, không dùng cached output của admin A phục vụ caller B.
- Input malformed, negative paging, search vượt trần, unknown properties => `400` theo error contract hiện hành; body vượt giới hạn => `413`. Lỗi authority theo boundary hiện hữu (ví dụ `503` khi security authority không khả dụng), không fail-open.
- HTTP lookup response phải có `Cache-Control: no-store`; client không lưu vào shared offline/browser cache hoặc dùng kết quả cũ làm căn cứ authorization. Warehouse giữ SQL command timeout **5 giây** hiện có. **Role Lookup mới phải đặt và kiểm chứng timeout 5 giây tường minh** cho connection trước khi gọi reader; `AdministrationReadEndpoint`/`ListRolesAsync` hiện không tự đặt command timeout này. Không đổi timeout của `AdminRoleList` hiện có như một side effect.
- Khi host không mở Administration surface, `AdminRoleLookup` không được trở thành một đường public để vượt qua policy. Điều kiện profile và route inventory kiểm bằng integration.

## 5. OpenAPI, SDK, compatibility

- `WarehouseLookup` giữ nguyên method/path, request and response shapes, operationId và id type; không xoá/bẻ API mà SDK hiện có đang gọi.
- `AdminRoleLookup` là operation additive. Đồng bộ `ApiOpenApiDocument`, typed schemas, `ApiOperationCapabilities`, exposed operation list trong `/me` và tests đối chiếu metadata/endpoint. Nếu version contract hiện tại `1.7.0`, candidate có thể là `1.8.0`; dùng tool comparator/transition manifest của repo và kiểm schema thực tế trước khi chốt.
- Generator phải sinh `adminRoleLookup(...)` TypeScript và `AdminRoleLookupAsync(...)` .NET (tên thực tế do generator hiện hữu xác nhận); RoleId là number/int32 trong TS và int trong C#, không dùng `any/object` để bù thiếu schema.
- Transport/error/refresh SDK tái sử dụng code hiện tại, không copy token/refresh logic vào mỗi lookup. Read-only lookup có thể retry khi error handling hiện tại cho phép, nhưng không được dùng kết quả đã cache để vượt permission.
- Test cả direct HTTP và generated SDK; có ít nhất một sample consumer gọi Role lookup không import `@serenity-is/corelib`.

## 6. Cố ý chưa cam kết

Không có arbitrary `/Lookups/{key}` router, batch resolve selected IDs, cascading lookup, tree lookup, cross-table join projection, lookup User hay permission-grant catalog trong SAPI-08. Khi client editor cần giữ nhãn của ID ngoài trang, đề xuất `ResolveByIds` qua PR sau với bounded ID count, record-scope và negative tests riêng; không tự thêm vì được gọi chung là "lookup".
