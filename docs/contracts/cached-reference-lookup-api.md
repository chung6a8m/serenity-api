# Cached Reference Lookup API — SAPI-10 (PLANNED, chưa triển khai)

Contract **dự kiến**, không phải HTTP/OpenAPI đã xuất từ runtime. Hợp đồng [lookup SAPI-08](lookup-api.md) và [Permission Tree SAPI-09](permission-tree-api.md) tiếp tục giữ nguyên. [ADR-006](../decisions/ADR-006-cached-reference-lookups.md) · [Acceptance](../verification/cached-reference-lookups-acceptance.md).

## Operation và quyền

| Thuộc tính | Dự kiến |
| --- | --- |
| Method/route | POST /api/v1/Administration/Role/Reference |
| Operation ID | AdminRoleReference |
| DTO | AdminRoleReferenceRequest → AdminRoleReferenceResponse |
| Authorization | OpenIddict bearer + administration.read + Serenity Administration:Security, kiểm tra **trên mỗi request** |
| JSON | PascalCase, strict unknown fields, AdminJsonRequest 64 KiB |
| HTTP Cache | Cache-Control: no-store trên success/error; không ETag/304 cho POST |
| Version | Candidate API/TS/.NET SDK 1.10.0, chỉ nâng sau proof export/comparator |

Request cold:

~~~json
{}
~~~

Request revalidation:

~~~json
{"KnownRevision":"v1.012345abcdef"}
~~~

KnownRevision optional nullable ASCII string, tối đa 128 ký tự; null/absent/empty nghĩa là client không có revision. Mọi field lạ, sai kiểu, ký tự không thuộc ASCII, quá dài => 400 trước SQL snapshot. Không nhận Search/Sort/Take/Skip/RoleId, tên SQL, tenant, owner hoặc lookup key. Request không chứa quyền, user identity hay thông tin cho phép quyết định permission.

## Response 200

Toàn snapshot (minh họa; revision không phải giá trị runtime quan sát):

~~~json
{
  "Revision": "v1.012345abcdef",
  "Unchanged": false,
  "Entities": [
    {"RoleId": 5, "RoleName": "Điều phối"},
    {"RoleId": 9, "RoleName": "Quản trị kho"}
  ]
}
~~~

Với KnownRevision trùng snapshot hiện hành, **sau khi kiểm tra quyền**:

~~~json
{
  "Revision": "v1.012345abcdef",
  "Unchanged": true,
  "Entities": []
}
~~~

| Field | Semantics |
| --- | --- |
| Revision | Required opaque nonempty ASCII <=128; ứng dụng định nghĩa canonical digest theo schema và sorted RoleId/RoleName, không phải count/maxId/random. |
| Unchanged | Required bool. True chỉ khi KnownRevision trùng sau auth; không có nghĩa client có quyền từ lần trước. |
| Entities | Required array. Unchanged=false: toàn bộ 0..500 bản ghi; Unchanged=true: []; không có partial/More/TotalCount. |
| RoleId | Required positive int32, giống SAPI-08. |
| RoleName | Required string từ Role projection; không kèm Version/Permissions/Audit/Email/Password/User. |

Query server RoleId/RoleName theo RoleName ASC, RoleId ASC (cùng SQL collation như Role/Lookup); đọc nhiều nhất 501 dòng; command timeout 5 giây. Revision được tính trên bytes canonical của collection đã được sort cùng version schema v1. Thay name/create/delete làm thay đổi revision theo dữ liệu; thay UserRole/RolePermission không làm revision đổi nếu RoleId/RoleName không đổi. Khi data trống, Unchanged=false và Entities=[] vẫn hợp lệ; đừng suy diễn là cache hit.

## Giới hạn, errors và fallback

| HTTP | Ý nghĩa |
| --- | --- |
| 200 | Snapshot đầy đủ hoặc Unchanged=true theo revision |
| 400 | Invalid JSON, unknown member, KnownRevision sai kiểu/format hoặc vượt trần |
| 401 | No/invalid/expired/revoked bearer; cookie-only không thay thế |
| 403 | Thiếu scope hoặc Serenity permission hiện tại |
| 405/415 | Unsupported HTTP method/media type |
| 409 | ReferenceCatalogTooLarge: query thấy >=501 Role; tuyệt đối không trả đủ 500 rồi coi là full snapshot |
| 413 | Body vượt 64 KiB |
| 503 (hoặc error adapter hiện hữu) | SQL/security authority unavailable; không serve stale/fail-open |

Lỗi overflow không lộ tổng số row chính xác, để client tự quay về POST /api/v1/Administration/Role/Lookup (Search/Skip/Take). Không tự thêm pagination vào endpoint reference. Host profile không mở Administration vẫn trả 404; DynJS/DynamicData vẫn 404.

## Cache protocol / an toàn

Server dùng snapshot cache chung **chỉ** cho danh sách RoleId/RoleName đã chứng minh không phụ thuộc caller; trước mỗi response phải thực thi current authentication/scope/Serenity permissions. Có TTL tối đa 60s, invalidation ngay sau commit Create/rename/Delete qua app writer, guard để read-in-flight không republish snapshot cũ. Direct SQL DML trong host đang chạy không được hứa immediate invalidation; xem [runbook](../operations/cached-reference-lookups.md). Không cache error, partial snapshot hay HTTP response theo user.

Vì HTTP no-store, browser/proxy không lưu response. SDK helper opt-in giữ **application state in memory** của một auth context (khác HTTP cache), TTL tối đa 30s. Khi hết TTL, gửi KnownRevision; Unchanged=true chỉ tái dùng entities đã giữ của chính context đó. Nếu không có entities trong memory nhưng nhận Unchanged=true, yêu cầu lại bằng KnownRevision=null một lần hoặc trả lỗi rõ; tuyệt đối không biến thành danh sách rỗng giả. Sau 401/403, logout, switch user/client, clear; lỗi revalidate không được trả stale giả làm fresh. Dữ liệu trong bộ nhớ của client đã tải trước revoke có thể vẫn tồn tại cho đến clear/TTL; server kiểm quyền mới trên mọi HTTP request.

## SDK / OpenAPI

Thêm typed generated TS adminRoleReference(body) và .NET AdminRoleReferenceAsync(body), plus TS/.NET hand-owned helper session-memory (không chỉnh generated code bằng tay, không yêu cầu @serenity-is/corelib). Client lựa chọn helper, không mặc định bật persistent cache. /me.Operations có AdminRoleReference đúng AdministrationRead requirements. Host export OpenAPI 3.1, API operation capabilities, SDK, transition manifest 1.9.0→1.10.0 và packed consumer proof phải khớp actual HTTP. Existing WarehouseLookup, AdminRoleLookup, AdminPermissionTree không được breaking.
