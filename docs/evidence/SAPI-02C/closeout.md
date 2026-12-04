# SAPI-02C — Lookup, giới hạn và kiểm kê endpoint

| Thuộc tính | Giá trị |
| --- | --- |
| Trạng thái | `VERIFIED · LOCAL_VERIFIED` |
| Source đã kiểm chứng | `5eb6f223dbd6ec6531357cff88a0aefe4c79dc3f` trên `codex/sapi-02c` |
| Baseline | `8b7da11dd91281730785d44e223a3c49d084bdf1` trên `main` |
| Bắt đầu kiểm chứng | 2026-12-05 00:06:03 Asia/Bangkok |
| Môi trường | Windows 11 10.0.26300, .NET SDK 10.0.404, ASP.NET Core 10.0.15, SQL Server Developer 14.0.2150.2, Node.js 26.13.1, npm 12.2.3, Chrome 158.0.8127.89 |
| Profile | Development proof, database synthetic, OpenIddict 7.10.1, Serenity 10.12.0. Paging 50/200, body JSON mặc định 16 KiB và SQL command timeout 5 giây. |
| Contract | [OpenAPI 3.1, artifact 1.1.0](../../contracts/api-v1.openapi.json), SHA-256 `c6e8621a20c1649c583becc914571b32c325b1f16d9ee24747bd5dd18d91fff1` |

## Nghiệm thu

| Acceptance | Kết quả quan sát |
| --- | --- |
| ACC-BOUNDARY-006 · PASS | HTTP trên 205 bản ghi SQL trùng tên xác nhận trang ổn định theo khóa, default 50 khi `Take` vắng/`null`/`0`, trần 200 và `Take` hiệu lực. `Skip = int.MaxValue` vẫn trả trang rỗng hữu hạn. Các trường hợp bật/tắt count và `More` khớp contract. Paging âm trả `400`. Profile body 64 byte chấp nhận đúng 64 và trả `413` với payload vượt mức, kể cả không có `Content-Length` và dùng ký tự UTF-8 nhiều byte. |
| ACC-FILES-001 · PASS | Cookie-only nhận 401, bearer thiếu quyền nhận 403. Hai người dùng có quyền ở hai phạm vi truy cập cùng URL và body theo thứ tự A/B/A, mỗi người chỉ thấy bản ghi của mình. Lookup chỉ trả `WarehouseId` và `Name`, có `no-store`, tìm theo Code/Name và báo `More`. List trả count trong cùng phạm vi. Retrieve bản ghi của người khác trả 404. Upgrade từ schema trước 02C giữ bản ghi cũ dùng chung. |
| ACC-FILES-002 · NOT_APPLICABLE | Upload, download và đường dẫn tĩnh đóng trong profile. Kiểm kê `EndpointDataSource` và HTTP thử GET/POST trên các đường file trả 404. Feature file nằm ngoài increment đã chọn. |
| ACC-FILES-003 · PASS | HTTP chặn criteria sai dạng/sâu/rộng, GUID sai, field nội bộ, cờ server-only, sort trùng field, yêu cầu distinct/aggregate và yêu cầu ẩn toàn bộ projection. Observer SqlClient thấy truy vấn hợp lệ dùng timeout 5 giây. Các payload bị từ chối không phát lệnh SQL Warehouse. |

[Kiểm kê mặt HTTP](endpoint-inventory.md) ghi những route đang mở và các đường đã đóng, gồm `Warehouse/Dispose`, DynamicData, DynJS, file, export và admin/demo. Trước khi thêm convention, GET `Warehouse/Dispose` trả 401. Kiểm thử sau khi áp dụng convention xác nhận 404. Host vẫn phục vụ trang login, discovery, token và các route phiên trong Development proof.

DTO giới hạn bám cơ chế `JsonRequestAttribute` của Serenity và khai báo metadata binder body bằng null binder của package. Native List/Retrieve handlers xử lý SQL, count và paging. Scope áp dụng trong query của cả ba đường đọc. [Convention upstream tại commit pin](https://github.com/serenity-is/Serenity/blob/96f7432b8a8616bc545c010dcc47346d38a6c21b/src/web/Mvc/ServiceEndpoints/ServiceEndpointActionModelConvention.cs)

## Tái lập

Restore theo lock và build Debug đạt 0 lỗi, 0 cảnh báo. Suite SQL/TestServer đạt **169/169**, .NET SDK **17/17**, TypeScript **19/19** và generator/comparator **6/6**, đều 0 fail và 0 skip. OpenAPI xuất từ host trùng byte với snapshot. Comparator in diff với baseline và xác nhận cặp SHA-256 đã ghi. Hai probe qua Chrome và Kestrel HTTPS thực hiện PKCE, gọi Lookup thành công với reader và nhận 403 với user thiếu quyền. Các luồng refresh, restart và mất response 02B tiếp tục chạy trong cùng proof.

```powershell
$env:SAPI_SQL_TEST_CONNECTION = 'Server=tcp:localhost,1433;Database=master;Integrated Security=True;Encrypt=True;TrustServerCertificate=True'
dotnet tool restore
dotnet restore SerenityApi.slnx --locked-mode
dotnet build SerenityApi.slnx --no-restore
dotnet test --project tests/SerenityApi.IntegrationTests/SerenityApi.IntegrationTests.csproj --no-restore --no-build
dotnet test --project tests/SerenityApi.SdkTests/SerenityApi.SdkTests.csproj --no-restore --no-build
npm --prefix clients/typescript-sdk ci --ignore-scripts --registry=https://registry.npmjs.org
npm --prefix clients/typescript-sdk test
node --test scripts/api-contract.test.mjs
node scripts/api-contract.mjs check
node scripts/sdk-fixture.mjs check
```

[Xuất artifact từ host](../../operations/bootstrap.md#xuất-và-kiểm-tra-contract-sapi-02b) và [chạy hai probe HTTPS](../../operations/bootstrap.md#chạy-proof-sapi-00c).

## Artifact local

Các log dưới `artifacts/SAPI-02C/` lưu kết quả kiểm chứng trên máy phát triển.

| Tệp | SHA-256 |
| --- | --- |
| `build.txt` | `0b4baea09a2b028d81fe1c171ec1ccd136270ea0c010aa57c597d034f07b7428` |
| `suite.txt` | `4bc646797ef558adeac0004a8b0775fc60c8a188b901b3edef91b87296ad5c8e` |
| `dotnet-sdk.txt` | `242a3c593927515142243c1717842c402b65053918fe785fed920ca67c27d25d` |
| `typescript-sdk.txt` | `f7e46d56626cfb3dc55c9253e4805f7cded9dcc7fe1cd9e3e7a4d71609cac558` |
| `comparator-tests.txt` | `c5b56356a13da4c62e95730d5cdcc0dcdc30eb0033dd1c0c7dff1c92b8c58a49` |
| `contract-transition.txt` | `a422f75629590c8a719976a315e1c5c3e3098a895ed48a06c475130a159c9af9` |
| `client-flow.txt` | `6b00c5a386510facf346d8fc078f94cfe532df21817b6577f2d4e85191f008d6` |

## Phạm vi tích hợp

Migration `20261204160000` áp dụng trước khi chạy host mới. Bản ghi owner-bound dùng cột `ReadOwnerUserId` thuộc schema ứng dụng. Các binary trước 02C phải rời đường phục vụ Warehouse trước khi gán owner. Cơ chế gán owner qua API và mô hình tenant sản phẩm chưa thuộc lát cắt này. [Hướng dẫn nâng cấp](../../operations/bootstrap.md#nâng-cấp-proof-lên-sapi-02c)

Proof bảo toàn mục tiêu 0 patch Serenity core và áp dụng cho profile Development. File, export và admin/demo giữ trạng thái đóng. Kết quả Main CI thuộc bước sau tích hợp.
