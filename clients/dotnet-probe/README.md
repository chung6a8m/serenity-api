# .NET probe Warehouse và refresh

Probe dùng [SDK sinh từ OpenAPI](../dotnet-sdk/Generated.cs) để gọi Warehouse, `/me` và session list, kiểm tra payload PascalCase và giải mã service errors. Duende.IdentityModel 8.1.0 tạo request authorize và đổi code. Kestrel chỉ lắng nghe loopback để nhận callback của system browser. Probe có lockfile riêng và chạy độc lập với solution server.

## Build và chạy thủ công

Cần .NET SDK **10.0.404** và host Development HTTPS với database synthetic theo [hướng dẫn bootstrap](../../docs/operations/bootstrap.md). Migration đăng ký `sapi-dotnet-probe` với callback `http://127.0.0.1:4174/callback`.

Từ thư mục repository:

```powershell
$env:SAPI_PROBE_AUTHORITY = 'https://localhost:5081'
dotnet restore clients/dotnet-probe/SerenityApi.DotnetProbe.csproj --locked-mode
dotnet build clients/dotnet-probe/SerenityApi.DotnetProbe.csproj --no-restore
dotnet run --project clients/dotnet-probe/SerenityApi.DotnetProbe.csproj --no-build -- reader
dotnet run --project clients/dotnet-probe/SerenityApi.DotnetProbe.csproj --no-build -- reader --refresh
dotnet run --project clients/dotnet-probe/SerenityApi.DotnetProbe.csproj --no-build -- denied
```

Với mỗi lệnh `run`, đăng nhập tài khoản synthetic tương ứng trong browser và xác nhận **Allow**. Dùng phiên riêng hoặc xóa cookie của authority trước lượt tiếp theo nếu browser giữ phiên đăng nhập trước đó. Probe chờ callback tối đa năm phút. Transport SDK gửi access token trong header Bearer qua HTTPS. Transport sở hữu handler với cookie và redirect tự động bị tắt. Token và code chỉ ở bộ nhớ.

Kỳ vọng `reader` đọc đúng fixture bằng List/Retrieve và xác nhận field selection. `reader --refresh` yêu cầu hai lần lấy access token đồng thời, chờ cùng một lần xoay refresh token rồi kiểm tra kết quả đọc. Kỳ vọng `denied` nhận 403 và `AccessDenied` từ cả hai action. Xem [web probe](../web-probe/README.md#chạy-lại-cả-hai-probe-qua-chrome) để chạy cả hai tự động, gồm ca callback sai state.

Probe xin `warehouse.read offline_access` và giữ token trong bộ nhớ của từng tiến trình. Nếu refresh lỗi hoặc mất phản hồi, probe bỏ cặp token và thoát với mã `3`. Chạy lại để bắt đầu một lượt đăng nhập tương tác với `prompt=login` và PKCE mới.
