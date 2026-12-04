# Hồ sơ kiểm chứng SAPI-01A

**Trạng thái** `VERIFIED` · `LOCAL_VERIFIED` trên nhánh `codex/sapi-01a`. Source chạy kiểm chứng là `84b4eb7f610b918380fdb2bb7e8591dff2c24fb8`. Phạm vi theo [thẻ increment](../../roadmap/increments.md#sapi-01a--membership-và-password-policies) và [ma trận nghiệm thu](../../verification/acceptance-matrix.md).

Ứng dụng lưu hash có tiền tố `v1$` từ ASP.NET Core Identity V3 `PasswordHasher`. Migration `20261204140000` mở rộng `Users.PasswordHash` từ 86 lên 256 ký tự, đồng bộ với `UserRow`. Login đọc tài khoản hiện hành từ SQL và chỉ nâng hash Serene legacy sau khi xác minh thành công. Cập nhật so khớp credential cũ theo byte cùng ID, username, nguồn và trạng thái. Form `/Account/ChangePassword` dùng cookie, CSRF và mật khẩu hiện tại. Sau khi đổi, form xóa cookie phiên đang sử dụng và yêu cầu đăng nhập lại.

Account hiện hành, `IPasswordSignInPolicy` và `IAccountSetupRequirement` được kiểm tra ở login, authorize, lúc đổi code và trước khi cookie được tự gia hạn. Throttle trong tiến trình giới hạn 50 lượt/30 phút theo ID tài khoản, dùng username chuẩn hóa cho tài khoản chưa tìm thấy. Đăng nhập giới hạn riêng 300 lượt/30 phút theo địa chỉ kết nối.

## Kết quả

| Acceptance | Kết quả quan sát trên SQL Server và TestServer | Trạng thái |
| --- | --- | --- |
| ACC-MEMBER-001 | Mật khẩu sai giữ nguyên hash legacy. Login đúng đổi sang `v1$`; login lại giữ nguyên hash mới. Đổi hoa thường trong digest mới làm login bị từ chối. | PASS · LOCAL_VERIFIED |
| ACC-MEMBER-002 | Ca tạo credential dùng API nội bộ và lưu bản ghi synthetic. Reset dùng cùng dịch vụ ghi. Form đổi mật khẩu từ chối thiếu CSRF và sai mật khẩu hiện tại. Mật khẩu cũ bị từ chối sau đổi hoặc reset, mật khẩu mới đăng nhập được. Metadata Row khớp kích thước SQL. | PASS · LOCAL_VERIFIED |
| ACC-MEMBER-003 | Sai mật khẩu, inactive, tài khoản thiếu và lượt bị throttle cùng trả thông báo chung, không cấp cookie đăng nhập. Ca SQL collation chứng minh hai username quy về một ID dùng cùng bộ đếm. Một IP đạt hạn không khóa IP khác. | PASS · LOCAL_VERIFIED |
| ACC-MEMBER-004 | Policy và setup đều được thử riêng. Login mới bị từ chối. Cookie qua nửa vòng đời không được gia hạn. GET authorize và consent POST không cấp code cho cookie bị từ chối. Code có trước khi áp dụng yêu cầu không đổi được token. Gỡ yêu cầu trong fixture khôi phục luồng. Password grant trả lỗi giao thức. | PASS · LOCAL_VERIFIED |
| ACC-MEMBER-005 | Đọc credential cũ từ SQL, giữ rehash tại barrier, cho reset commit trong SQL rồi thả lần ghi có điều kiện của rehash. Rehash cập nhật 0 hàng; chỉ mật khẩu reset còn đăng nhập được. Snapshot cũ bị từ chối cả khi hash đã lưu chỉ đổi hoa thường. | PASS · LOCAL_VERIFIED |
| ACC-MEMBER-006 | GET/POST signup, forgot/reset và các route quản trị user được thử đều trả 404. Validator từ chối đăng nhập bằng hash cache của tài khoản LDAP. | PASS · LOCAL_VERIFIED |

## Tái lập

Chạy ngày 04/12/2026 lúc 18:37 ICT trên Windows 11 x64, SDK .NET 10.0.404, ASP.NET Core/.NET runtime 10.0.15 và SQL Server Developer 14.0.2150.2, collation `SQL_Latin1_General_CP1_CI_AS`. Serenity 10.12.0, OpenIddict 7.10.1 và các lock file giữ nguyên. Host chạy profile proof, seed synthetic và tạo database riêng cho fixture. Đặt `SAPI_SQL_TEST_CONNECTION` bằng kết nối tới SQL Server synthetic có quyền tạo database. Lần chạy local dùng Windows Integrated Security.

```powershell
dotnet restore SerenityApi.slnx --locked-mode
dotnet build SerenityApi.slnx --no-restore
dotnet test --project tests/SerenityApi.IntegrationTests/SerenityApi.IntegrationTests.csproj --no-restore --no-build
```

Build có 0 warning và 0 error. Suite đạt 60/60, 0 failed, 0 skipped. Log local nằm trong thư mục bỏ qua khỏi Git `artifacts/SAPI-01A/local-verification.txt`, SHA-256 `C9AB1B58DED9FA6D8A4627A1385DE005E817803A12BAE0E33603AAB2B4FEF62B`. [Workflow PR](https://github.com/chung6a8m/serenity-api/actions/workflows/bootstrap.yml?query=branch%3Acodex%2Fsapi-01a) lưu kết quả SQL, build và probes riêng.

## Giới hạn và trạng thái tích hợp

- Admin UI, signup, directory và reset công khai đang đóng. Tạo và reset credential được kiểm chứng qua contract nội bộ và SQL. Host hiện chưa định tuyến quy trình hoàn tất setup. Fixture chứng minh việc thực thi các yêu cầu setup đã đăng ký.
- TestServer chạy migration thật trên database fixture mới và sau đó thêm hash legacy để kiểm chứng tương thích. Migration giữ chiều rộng cột khi chạy xuống. Binary legacy cần được nâng cấp để đọc credential đã chuyển sang định dạng mới.
- SAPI-01C sở hữu revision và thu hồi các phiên hoặc token khác sau khi đổi/reset mật khẩu. SAPI-01A chỉ kiểm chứng việc vô hiệu hóa mật khẩu cũ và xóa cookie của form đổi mật khẩu hiện tại.
- Thay đổi nằm trong mã ứng dụng với 0 patch Serenity core. Trạng thái `CLOSED` cần bằng chứng của bản tích hợp vào nhánh mặc định theo [evidence policy](../../verification/evidence-policy.md).
