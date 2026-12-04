# Closeout SAPI-00A

- Trạng thái **VERIFIED (LOCAL_VERIFIED)** cho [card SAPI-00A](../../roadmap/increments.md#sapi-00a--baseline-có-thể-tái-lập). Nhánh `codex/sapi-00a`, source chạy trên clone sạch `28bf74fca7a8b1c2351358bcdce6f607a53f4b4e`.
- Phiên chạy ngày 04/12/2026 lúc 16:26 ICT, Windows x64 build 26300, SDK .NET `10.0.404`, ASP.NET Core runtime `10.0.15`. SQL Server 2017 Developer 64-bit `14.0.2150.2`, xác thực Windows qua TCP loopback. Phiên local dùng server cài trực tiếp.
- SQL image của workflow Ubuntu được pin tại SQL Server 2022 CU28 với digest `sha256:e10cd49443c94dbdcb7a050987db22ff4d8c87052ac53768abe1ed848d3fcef6` ([workflow](../../../.github/workflows/bootstrap.yml)). Kết quả trên image cần bằng chứng từ run CI tương ứng.

## Kết quả

| Acceptance ID | Expected | Observed | Kết quả | Artifact |
| --- | --- | --- | --- | --- |
| ACC-BASE-001 | Checkout mới, package/tool pins, restore/build tái lập | Clone mới dùng NuGet packages và HTTP cache riêng. Tool restore và locked restore thoát 0, lock hashes giữ nguyên. Build 0 warning, 0 error. | PASS · LOCAL_VERIFIED | `tools.txt`, `restore.txt`, `locks.txt`, `build.txt` |
| ACC-BASE-002 | Dùng framework package upstream, host khởi động theo cấu hình | Patch Serenity core bằng 0. Kestrel trả HTTP 200 với đúng `{"Status":"ok"}`. TestServer kiểm kê đúng một route `GET /health/live`; các đường login, admin, DynamicData, demo và Warehouse thử đều trả 404. | PASS · LOCAL_VERIFIED | `kestrel-smoke.txt`, `test.txt` |
| ACC-BASE-003 | Migration membership chạy trên DB sạch và user seed bền qua restart | CLI migration ghi các version `20141103140000`, `20141111113000`, `20261105120000`. User seed ID 1, `sapi-bootstrap`, bất hoạt. Test xác nhận đúng database, ghi display name synthetic, tạo lại host, chạy lại migration và đọc được giá trị đã ghi qua Serene user service. Một test pass, 0 fail, 0 skip. | PASS · LOCAL_VERIFIED | `kestrel-smoke.txt`, `test.txt` |

## Tái lập

```powershell
dotnet tool restore
dotnet restore SerenityApi.slnx --locked-mode
dotnet build SerenityApi.slnx --no-restore
dotnet test --project tests/SerenityApi.IntegrationTests/SerenityApi.IntegrationTests.csproj --no-restore --no-build -- --filter-class '*BootstrapTests'
./scripts/New-SyntheticDatabase.ps1
dotnet run --project src/SerenityApi.Web --no-build --no-launch-profile -- --migrate
```

Lần chạy ghi nhận ở trên khởi động DLL đã build bằng `dotnet src/SerenityApi.Web/bin/Debug/net10.0/SerenityApi.Web.dll --urls http://127.0.0.1:<port>` với cổng loopback được chọn lúc chạy. Xem [hướng dẫn bootstrap](../../operations/bootstrap.md) để chuẩn bị biến môi trường, dùng `dotnet run` và kiểm tra HTTP. Xem [upstream baseline](../../references/upstream-baseline.md#baseline-thực-thi-sapi-00a) và [danh mục seed](../../../src/SerenityApi.Web/Upstream/README.md) cho provenance và package/module giữ trong host.

## Artifact local và SHA-256

Các raw output có thể tái tạo trong `artifacts/SAPI-00A/` của checkout tác giả. Thư mục này được Git bỏ qua.

```text
C24AC2805994C1403D68828D3EF2F288D1EBDDE80F33126BB0B4ACB7B9CA081D  build.txt
9292F6A42DE0BA8DE3510AFB8ED8CADF4288F235562DE0BFDEEFA8953FBA2315  environment.txt
37EC398EF478A094E5F8FADB921E0E127A12ABB25D00E5D2ACB8ABF85331294B  kestrel-smoke.txt
E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855  kestrel.stderr.log
1887F0B72126B67CF3F08558186118F7A2FDCF174E386E7414DD0F5BF53F243D  kestrel.stdout.log
4F313AA062AB6E18E31FEE6D9B6075758F41DE18C76DC6777FD02E2D55405581  locks.txt
C6B3490C6E08DDA6402BF5F13AC302C73992E7B915ED97901D6E51BEA5A8D0BD  restore.txt
C252013DF4F3553BB37A7FD250D41FE306C57D97F39158A97B866E6A03E888F8  test.txt
B5E4598E1BFF9881442E8F3D761AE2499D2BFD95AE3C1C2413FB55BCD099F7A0  tools.txt
```

## Bước kế tiếp

SAPI-00B dùng host và SQL fixture này để kiểm chứng OpenIddict, login cookie, bearer, principal và Warehouse/List. 00A xác nhận migration tiến và đọc lại dữ liệu membership. Nghiệm thu rollback production, xử lý file và các handler ghi dữ liệu thuộc các increment triển khai chức năng tương ứng.
