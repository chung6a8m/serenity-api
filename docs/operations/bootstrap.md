# Chạy baseline SAPI-00A

Cần .NET SDK **10.0.404** và một SQL Server dành cho dữ liệu synthetic. Xem [các phiên bản](../references/upstream-baseline.md#baseline-thực-thi-sapi-00a) và [hồ sơ kiểm chứng](../evidence/SAPI-00A/closeout.md).

## Restore và build

Từ thư mục chứa `SerenityApi.slnx` chạy:

```powershell
dotnet tool restore
dotnet restore SerenityApi.slnx --locked-mode
dotnet build SerenityApi.slnx --no-restore
```

`NuGet.config` chỉ dùng NuGet.org. Host này chưa cần Node/npm. Sergen được khóa cho công việc sinh mã về sau.

## Tạo DB và khởi động host

Trên Windows có SQL Server và `sqlcmd.exe`, chạy trong cùng phiên PowerShell. Tài khoản Windows cần quyền tạo database trên SQL Server local.

```powershell
./scripts/New-SyntheticDatabase.ps1
dotnet run --project src/SerenityApi.Web --no-build --no-launch-profile -- --migrate
dotnet run --project src/SerenityApi.Web --no-build --no-launch-profile -- --urls http://127.0.0.1:5080
```

Trong một terminal khác, kiểm tra `curl.exe --fail http://127.0.0.1:5080/health/live`. Kết quả là HTTP 200 với `{"Status":"ok"}`. Endpoint kiểm tra tiến trình HTTP. Bài kiểm thử SQL bên dưới kiểm tra kết nối và schema.

Với SQL Server khác, tạo một database synthetic trống và đặt `ConnectionStrings__Default__ConnectionString` bằng cấu hình cục bộ của môi trường. Đặt `ConnectionStrings__Default__ProviderName` thành `Microsoft.Data.SqlClient`. Chạy lệnh migration trước khi khởi động host. Dùng tài khoản có quyền sửa schema cho lệnh migration và giữ connection string có mật khẩu trong cấu hình riêng của môi trường.

FluentMigrator áp dụng ba migration theo thứ tự `20141103140000`, `20141111113000`, `20261105120000` và ghi vào `VersionInfo`. Seed `sapi-bootstrap` có ID 1, bất hoạt và không có mật khẩu được cấp. Host thường chỉ khởi động HTTP. Khi cần áp dụng schema, chạy `--migrate` từ một tiến trình duy nhất. Nếu migration lỗi, giữ nguyên lỗi để chẩn đoán, kiểm tra `VersionInfo` và sửa nguyên nhân trước khi chạy lại. Với dữ liệu synthetic có thể bỏ, dừng host rồi tạo database synthetic mới để tái lập từ đầu. Database thao tác thủ công mang tên `SapiManual_...` do script in ra và có thể xóa sau khi dừng host.

## Kiểm thử với SQL thật

Trên máy Windows local có SQL Server chạy TCP 1433:

```powershell
$env:SAPI_SQL_TEST_CONNECTION = 'Server=tcp:localhost,1433;Database=master;Integrated Security=True;Encrypt=True;TrustServerCertificate=True'
dotnet test --project tests/SerenityApi.IntegrationTests/SerenityApi.IntegrationTests.csproj --no-restore --no-build -- --filter-class '*BootstrapTests'
```

`TrustServerCertificate=True` ở đây dành cho SQL synthetic local. Với máy chủ khác, cung cấp trust configuration và xác thực phù hợp qua cùng biến môi trường.

`ApiFixture` tạo và dọn một database `SapiBootstrap_<guid>` cho test class, rồi cung cấp `HttpClient CreateClient()`. Tài khoản test cần quyền tạo/xóa database do chính fixture tạo. Test kiểm tra HTTP qua ASP.NET Core TestServer, áp dụng migration thật và truy vấn lại user bằng Serenity trên host mới. Workflow [bootstrap](../../.github/workflows/bootstrap.yml) chạy cùng test trên Ubuntu và SQL Server 2022 CU28 với digest cố định.
