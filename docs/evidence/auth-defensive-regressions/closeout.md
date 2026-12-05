# Kiểm chứng hồi quy định danh và CSRF

Lượt chạy 05/12/2026, 13:31–13:32 (UTC+07:00), trên Windows 11 x64 với SDK .NET `10.0.404`, runtime ASP.NET Core `10.0.15`, SQL Server Developer `14.0.2150.2` và Node `26.13.1`. Source kiểm thử `d2490d7e597f51d652793a34bc2f501b6ad839b1`, từ `main` tại `c8e6faba5529ee04ae82306b20f1fbbbb869bcb6`. Mỗi lệnh SQL integration bên dưới khởi tạo database synthetic riêng qua `AuthenticationFixture` và dọn database sau khi chạy. HTTP đi qua pipeline ứng dụng thật trong ASP.NET Core TestServer.

| Acceptance | Hồi quy trên source chuẩn | Mutant riêng |
| --- | --- | --- |
| `ACC-MUTATION-004` | `1/1 PASS · LOCAL_VERIFIED`. Sau khi tên cũ được cấp cho B có ID khác và không có `Warehouse:Read`, token cũ, token refresh và token đăng nhập mới của A đều trả subject, NameIdentifier, canonical username và quyền của A. Warehouse/List chỉ trả bản ghi dùng chung, loại bản ghi riêng của B. | Username `NOT_VERIFIED` |
| `ACC-MUTATION-005` | `3/3 PASS · LOCAL_VERIFIED`. Login, consent và logout chạy độc lập với cookie/form thật, từ chối các lần gửi thiếu hoặc sai antiforgery có và không có header cũ. Login vẫn yêu cầu xác thực, consent chưa cấp authorization/token và logout giữ bearer hoạt động. Form có antiforgery hợp lệ hoàn thành từng action. | CSRF `NOT_VERIFIED` |

Không có pha mutant build, FAIL hay restore. Provenance của [nhánh cache quyền](../SAPI-01C/closeout.md) và [nhánh record scope](../SAPI-04B/closeout.md#acc-mutation-005--oracle-phạm-vi-bản-ghi) áp dụng theo hồ sơ gốc. Kết quả HTTP ở đây dùng TestServer. Chrome/Kestrel nằm ngoài lượt chạy này.

## Lệnh tái lập

Đặt `SAPI_SQL_TEST_CONNECTION` trỏ tới SQL Server thử nghiệm với tài khoản có quyền tạo và xóa database synthetic. Lượt local dùng Windows Integrated Authentication trên máy local.

```powershell
dotnet tool restore
dotnet restore SerenityApi.slnx --locked-mode
dotnet build SerenityApi.slnx --no-restore
$project = 'tests/SerenityApi.IntegrationTests/SerenityApi.IntegrationTests.csproj'
dotnet test --project $project --no-restore --no-build -- --filter-method '*RefreshKeepsTheStableSubjectWhenUsernameIsReassigned'
dotnet test --project $project --no-restore --no-build -- --filter-method '*RequiresAntiforgeryEvenWithLegacyHeader'
dotnet test --project $project --no-restore --no-build
```

## Đối chứng âm ở lớp test

Lượt chạy 05/12/2026 lúc 13:48 (UTC+07:00) trên Windows 11 và .NET SDK `10.0.404`. Source test `b4f0849e89ce48ce68225ba889e8eafc84d6956d`. Cả **9/9 ca đạt PASS · LOCAL_VERIFIED**, 0 fail, 0 skip. Các ca dùng lại assertion của regression HTTP với dữ liệu quan sát tổng hợp trong bộ nhớ.

| Acceptance | Đối chứng | Kết quả quan sát |
| --- | --- | --- |
| `ACC-MUTATION-004` | Sai subject, permission, NameIdentifier, canonical username hoặc có thêm bản ghi ngoài phạm vi. Mỗi ca thay đổi một quan sát. | 5/5 ca xác nhận assertion tương ứng báo lỗi. |
| `ACC-MUTATION-005` | HTTP `400` kèm cookie đăng nhập tổng hợp, có authorization hoặc access token sau consent, hoặc mất truy cập bearer sau logout. | 4/4 ca xác nhận assertion về tác dụng phụ báo lỗi dù status của POST vẫn là `400`. |

Đối chứng này kiểm tra assertion trên phản hồi và state tổng hợp. Phạm vi kết quả dừng ở lớp test. Các ca đối chứng chạy không cần SQL hay host, còn regression HTTP tiếp tục dùng TestServer và SQL Server thật. Cả hai mutation proof riêng giữ `NOT_VERIFIED`.

```powershell
dotnet test --project tests/SerenityApi.IntegrationTests/SerenityApi.IntegrationTests.csproj --no-restore --no-build -- --filter-class '*AuthenticationOracleTests'
```
