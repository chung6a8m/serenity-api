# Web probe Warehouse và refresh

Probe chạy TypeScript trong Chrome và gọi Warehouse, `/me` và session list qua [SDK sinh từ OpenAPI](../typescript-sdk/src/generated.ts). Nó dùng `oauth4webapi` 3.8.9 cho PKCE, kiểm tra callback state và đổi authorization code. Source và dependency graph của probe độc lập với assembly server và Serenity corelib.

## Build và chạy thủ công

Cần Node.js **26.13.1**, Chrome, và host Development với chứng chỉ HTTPS được máy và Chrome tin cậy. Chuẩn bị database synthetic, áp dụng migration, chạy host và tạo dữ liệu thử như mô tả trong [hướng dẫn bootstrap](../../docs/operations/bootstrap.md). Migration đăng ký `sapi-web-probe` với callback `http://127.0.0.1:4173/callback`.

Từ thư mục repository:

```powershell
$env:SAPI_PROBE_AUTHORITY = 'https://localhost:5081'
npm --prefix clients/web-probe ci --ignore-scripts
npm --prefix clients/web-probe run build
npm --prefix clients/web-probe start
```

Mở [probe loopback](http://127.0.0.1:4173/). Chọn **Check Warehouse reads** với tài khoản có `Warehouse:Read` và **Check access denial** với tài khoản thiếu quyền đó. Mở phiên Chrome riêng cho mỗi tài khoản để cookie tại authority tương ứng với tài khoản muốn thử. Mỗi lượt có bước xác nhận **Allow** tại authority.

Kết quả reader xác nhận `List` và `Retrieve` trả 200, đọc đúng record synthetic, trả số phân trang và bỏ `Note` khi gửi `ExcludeColumns`. Kết quả denied xác nhận SDK giải mã 403 cùng `Error.Code = AccessDenied` từ cả hai action. Cả hai lượt kiểm tra quyền công khai trong `/me` và phiên hiện tại. Token chỉ ở bộ nhớ. `sessionStorage` giữ state, PKCE verifier và thời hạn trong thời gian chuyển trang, rồi xóa transaction khi nhận callback.

Chọn **Refresh session and check Warehouse** để kiểm tra hai yêu cầu lấy access token cùng chờ một lần refresh. Probe thay cả cặp token sau phản hồi hợp lệ. Mỗi trang giữ family riêng, kể cả khi các tab dùng cùng cookie tại authority. Lần mở trang mới thực hiện authorization riêng. Nếu refresh lỗi hoặc mất phản hồi, probe bỏ cặp token và hiển thị **Sign in again** để bắt đầu PKCE mới với `prompt=login`.

## Chạy lại cả hai probe qua Chrome

Build [probe .NET](../dotnet-probe/README.md) ở cấu hình Debug. Cung cấp `SAPI_PROBE_AUTHORITY`, `SAPI_PROBE_READER_USER`, `SAPI_PROBE_READER_PASSWORD`, `SAPI_PROBE_DENIED_USER` và `SAPI_PROBE_DENIED_PASSWORD` trong môi trường tiến trình. Dùng tài khoản synthetic và giữ biến mật khẩu ngoài file cấu hình, command history và evidence.

```powershell
npm --prefix clients/web-probe run proof
```

Driver Playwright 1.57.0 tự mở web probe, điều khiển Chrome qua login, consent và callback, rồi thực hiện quy trình tương tự cho .NET probe trong phiên Chrome mới. Hai probe cùng kiểm tra từ chối callback sai state. Ca mất phản hồi chuyển một refresh thật đến authority, giữ lại response thành công, đợi timeout của trình duyệt và kiểm tra đăng nhập tương tác lại. Runner `scripts/contract-client-proof.mjs` còn khởi động lại tiến trình Kestrel trên cùng origin để kiểm tra access và refresh token đã cấp trước restart. Driver chỉ công bố phiên bản Chrome, kết quả assertion và bước thất bại nếu có. Khi chạy driver, để trống các cổng loopback 4173 và 4174.

Proof yêu cầu database chỉ chứa một Warehouse `00000000-0000-4000-8000-000000000001` với `Code = SAPI-DEMO`, `Name = Synthetic Warehouse` và `Note = Synthetic note`. Flow xin `warehouse.read offline_access` qua authorization code có PKCE S256. Các thao tác ghi Warehouse thuộc SAPI-03A và proof client cho CRUD thuộc SAPI-03B.
