# Administration API

Contract 1.4.0 mở các POST JSON ở `/api/v1/Administration`. Caller cần bearer có `administration.read` và quyền Serenity `Administration:Security`. Administration scope cấp cùng API audience hiện tại. Warehouse tiếp tục yêu cầu scope Warehouse.

| Route | Operation ID | Payload |
| --- | --- | --- |
| `User/List` | `AdminUserList` | `Skip`, `Take`, `Search`, `Sort`, `IsActive`, `RoleId` |
| `User/Retrieve` | `AdminUserRetrieve` | `UserId` |
| `Role/List` | `AdminRoleList` | `Skip`, `Take`, `Search`, `Sort` |
| `Role/Retrieve` | `AdminRoleRetrieve` | `RoleId` |
| `UserRole/List` | `AdminUserRoleList` | `UserId` |
| `UserPermission/List` | `AdminUserPermissionList` | `UserId` |
| `UserPermission/ListRolePermissions` | `AdminUserPermissionListRolePermissions` | `UserId` |
| `RolePermission/List` | `AdminRolePermissionList` | `RoleId` |
| `Permission/List` | `AdminPermissionList` | `Skip`, `Take`, `Search` |

List mặc định 50 và nhận tối đa 200 mỗi lần. `Search` tối đa 100 ký tự. User tìm theo Username, DisplayName và Email. Role tìm theo RoleName. `Sort` nhận tối đa ba tên trường theo allowlist trong triển khai. Hậu tố ` desc` đảo chiều. Kết quả phân trang gồm `Entities`, `Skip`, `Take`, `More` và `TotalCount`.

User/Role responses chứa `Version` nghiệp vụ dạng UUID. User projection gồm UserId, Username, DisplayName, Email, IsActive và Version. Role projection gồm RoleId, RoleName và Version. Association reads trả toàn bộ tập, cùng Version của owner. Tập hơn 1000 phần tử trả `409 AssociationSetTooLarge`. `ListRolePermissions` ở UserPermission trả tập raw role grants, còn Version thuộc user. Catalog trả PermissionKey, Title, Group, Implies và CanGrant. CanGrant là gợi ý khi đọc.

Body giới hạn 64 KiB. Input JSON strict từ chối field ngoài contract và sort ngoài allowlist. Response đặt `Cache-Control: no-store`. [OpenAPI snapshot](api-v1.openapi.json)

## Khởi tạo tài khoản quản trị

Đặt `PermissionService:SuperAdmins` rõ ràng trước khi chạy managed host với client có scope administration. Nếu cấu hình nhiều tên, đặt `Administration:BootstrapUsername` bằng một tên trong tập đó. Chạy migrations rồi dùng `dotnet $sapiHost --bootstrap-admin` để provision qua prompt ẩn hoặc stdin từ kênh secret. Lệnh dùng modern password hashing hiện có và có thể khởi tạo system user chưa có mật khẩu. Chạy lại báo trạng thái đã khởi tạo và giữ credential hiện tại. Khi root chưa sẵn, readiness và protocol/admin traffic của managed deployment trả 503.

`Version` được backfill bởi migration và được cập nhật bởi SQL triggers cho profile, credential, role membership và quyền gán. Constraint RoleName so sánh không phân biệt hoa thường theo `Latin1_General_100_CI_AS` sau trim. Sửa tên trùng có chủ đích trước khi migrate. [Runbook managed clients](../operations/managed-clients.md)
