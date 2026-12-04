# Triển khai, phục hồi và nâng cấp

## 1. Trạng thái của kế hoạch vận hành

Đây là runbook thiết kế cho ứng dụng sẽ được triển khai. Repository tài liệu chưa có executable, migration đã chạy, image deploy hoặc bằng chứng runtime. Những checklist dưới đây là điều kiện nghiệm thu ở `00A`, `04A` và `04B`, không phải các bước đã hoàn tất.

Mục tiêu đầu tiên là một host ASP.NET Core trên .NET 10, chứa API, authorization server OpenIddict và trang đăng nhập Serene tối thiểu; admin UI là phần tùy chọn. Linux là môi trường ứng viên cần proof thực tế. Chưa chọn nhà cung cấp cloud, hệ điều hành/distro, domain production, số instance hay topology sản phẩm cuối cùng. Tài liệu Microsoft mô tả cách chạy ASP.NET Core sau reverse proxy trên Linux, nhưng khả năng hỗ trợ nền tảng không chứng minh ứng dụng cụ thể đã deploy được. Nguồn: [ASP.NET Core trên Linux][linux-hosting].

Đọc cùng [hợp đồng API](../contracts/api-contract.md), [tích hợp client](../contracts/client-integration.md) và [vòng đời xác thực](../security/authentication-lifecycle.md). Các quy tắc security guard, refresh strict và thời hạn phiên lấy từ lifecycle; runbook này tập trung vào cách giữ các quy tắc đó qua restart, sự cố và upgrade.

## 2. Baseline và lock manifest

| Thành phần | Lựa chọn hiện tại | Điều phải ghi lại trước khi triển khai |
| --- | --- | --- |
| Runtime/SDK | .NET 10 | Bản SDK/runtime chính xác, target framework, cách cập nhật bản vá và lock file |
| Serenity | 10.12.0; mã nguồn đối chiếu tại `96f7432b8a8616bc545c010dcc47346d38a6c21b` | Các NuGet thực sự dùng, version/hash, restore graph và license của dependency |
| Serene seed | Mã Serene trong cùng commit baseline | Chọn seed từ source hoặc gói template đã xác minh; không giả định có `Serene.Templates` 10.12.0 |
| OpenIddict | 7.10.1 là ứng viên đã tìm thấy nguồn/package; commit nguồn `101aeb482264eed64c1b4b34bf8be11a50ff826b` | Restore/build trên .NET 10 và chạy proof trước khi gọi đây là tổ hợp tương thích |
| EF Core store | Store OpenIddict chính thức với `AuthDbContext` riêng | Version EF Core/provider, schema thực tế, migration, indexes và backup/restore |
| Database | SQL Server là baseline khuyến nghị cho proof | Version/edition, license, collation, timezone policy, connection và giới hạn vận hành; chưa là topology production đã chọn |
| Frontend | Build/deploy độc lập | Client registration, origins, redirect URI, contract/SDK version được hỗ trợ |

Nguồn Serenity và OpenIddict đã được pin giúp tái kiểm tra mã; một tag hoặc target framework trong `.csproj` không thay cho restore/build/integration test. Trạng thái tương thích hiện tại là **`NOT_VERIFIED`**. Các bản mẫu trong tài liệu upstream có thể ghi package version khác; không sao chép version đó đè lên lock manifest của dự án. Nguồn: [Serenity baseline][serenity-source], [OpenIddict candidate][openiddict-source].

Quy tắc dependency là dùng package nguyên bản và giữ số patch core ở mức 0. Nếu gặp thiếu điểm mở rộng, trước hết dùng endpoint, handler, behavior, policy, configuration hoặc adapter trong ứng dụng. Bất kỳ đề xuất fork/vá package phải là quyết định kiến trúc có nguyên nhân, phạm vi và chi phí nâng cấp rõ ràng; không được lén đưa vào release.

License phải được inventory theo thành phần thực sự đưa vào artifact. Serenity và Serene được nguồn baseline xác định là MIT; StartSharp và các module premium được phân biệt trong README. Không suy ra license hoặc quyền sử dụng Pro/StartSharp và mọi dependency bên thứ ba từ MIT của core. Demo/sample không mặc nhiên thuộc production và phải được tắt hoặc loại khỏi route/artifact theo capability inventory. Kiểm tra license của từng dependency đã pin là deliverable `00A`, không phải tuyên bố đã duyệt toàn bộ quyền sử dụng. Nguồn: [LICENSE baseline][serenity-license], [README baseline][serenity-readme].

## 3. Thành phần triển khai và dữ liệu bền vững

Baseline một host ứng dụng có các phụ thuộc sau:

| Thành phần | Trách nhiệm | Tính bền vững |
| --- | --- | --- |
| Reverse proxy/TLS ingress | HTTPS, host allowlist, giới hạn request và forwarded headers đáng tin | Cấu hình được quản lý; certificate có quy trình gia hạn |
| ASP.NET Core host | OpenIddict server/validation, native Serenity API, login UI | Binary/image bất biến theo release; không coi filesystem tạm là kho dữ liệu |
| Store nghiệp vụ/Serene | User, role, permission, membership, Warehouse, security revision/family guard theo thiết kế | Backup và migration riêng có kiểm soát |
| Store OpenIddict qua `AuthDbContext` | Client/application, scope, authorization, token | EF Core migration và dữ liệu bền vững; không tạo lại mỗi lần khởi động |
| Signing/encryption credentials | Bảo vệ token OpenIddict | Secret store hoặc certificate store có quyền truy cập tối thiểu và khả năng phục hồi |
| ASP.NET Core Data Protection key ring | Bảo vệ cookie và payload thuộc Data Protection | Giữ qua restart; phân biệt theo ứng dụng/môi trường |
| File storage, nếu mở upload | File đã gắn vào bản ghi và file tạm có hạn dùng | Storage bền vững, quyền và retention được thiết kế ở `02C` |

Một `AuthDbContext` riêng không bắt buộc đồng nghĩa một máy chủ database riêng. Việc dùng chung database vật lý hay tách database/schema cần chốt trong proof, sao cho quyền sở hữu table và migration không chồng lấn. Không chuyển user store Serene sang ASP.NET Core Identity chỉ để dùng store OpenIddict: official integration cho phép một `DbContext` thông thường. Nguồn: [OpenIddict EF Core integration][oidc-ef].

## 4. Cấu hình và secret

Mỗi môi trường cần bản kê cấu hình có người sở hữu; tên dưới đây là hạng mục thiết kế, chưa phải các option class đã tồn tại trong source:

| Nhóm | Nội dung cần cấu hình | Kiểm tra trước khi mở traffic |
| --- | --- | --- |
| URL/identity | Public issuer HTTPS, API base URL, public host | Discovery, issuer trong token và địa chỉ client cùng môi trường |
| Client | Client ID, loại public/confidential, redirect/post-logout URI, scopes | Không có wildcard rộng hoặc registration dev đi theo production |
| Database | Connection nghiệp vụ và auth, TLS, quyền database | Kết nối đúng môi trường, quyền runtime không thay quyền migration tùy tiện |
| Credentials | Tham chiếu signing key, encryption key, Data Protection key ring | Đọc được bằng identity host; không nằm trong image hoặc repository |
| Browser | Origins CORS và chính sách cookie/CSRF | Cookie-only không vào API; route cookie vẫn có CSRF; header skip không lách được |
| Limits | List 50/200, request size, timeout, rate limit, upload nếu có | Phản hồi rõ ràng, khớp proxy và app; không có đường client bỏ giới hạn |
| Telemetry | Log sink, correlation, retention, cảnh báo | Che token/secret, quyền đọc log và khả năng nối sự kiện qua các lớp |

Ví dụ cấu hình trong các bước triển khai sau này chỉ dùng placeholder như `<ISSUER_HTTPS_URL>`, `<DATABASE_SECRET_REFERENCE>` hoặc `<SIGNING_CERT_REFERENCE>`. Không commit chuỗi kết nối thật, password bootstrap, private key, file PFX, token, authorization code hoặc PKCE verifier. Không đưa “khóa production mẫu” có thể được sử dụng nhầm vào repository.

Runtime cần kiểm tra cấu hình bắt buộc khi khởi động và dừng rõ ràng nếu thiếu. Trường hợp không đọc được trạng thái bảo mật có thẩm quyền phải từ chối các thao tác phụ thuộc vào nó; không bật chế độ cho phép từ cache cũ để đạt readiness xanh.

## 5. HTTPS, proxy và ranh giới web/API

Chỉ tin forwarded headers từ proxy/network đã cấu hình. Scheme/host gốc phải được khôi phục trước các thành phần phụ thuộc vào URL công khai, để authorization redirect và kiểm tra transport security nhận đúng HTTPS. Không tắt yêu cầu HTTPS của OpenIddict production để che lỗi proxy. Nguồn: [OpenIddict ASP.NET Core integration][oidc-aspnet], [ASP.NET Core trên Linux][linux-hosting].

**Điều kiện mở login qua ingress.** Profile proof SAPI-01A tính quota theo `HttpContext.Connection.RemoteIpAddress` trong từng tiến trình. Nếu host chỉ thấy IP proxy, mọi login qua proxy đó sẽ dùng cùng quota. Trước khi mở login ra internet qua ingress, cấu hình Forwarded Headers Middleware trước kiểm tra HTTPS, xác thực và giới hạn đăng nhập. Chỉ nhận forwarded headers từ proxy hoặc dải mạng tin cậy với số hop đúng theo topology. Kiểm chứng trên ingress thật rằng hai nguồn client có quota độc lập và header tự khai từ nguồn không tin cậy không đổi địa chỉ dùng để tính quota. Trạng thái ingress cho login hiện là `NOT_VERIFIED`. [Hướng dẫn ASP.NET Core 10 về proxy và load balancer](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/proxy-load-balancer?view=aspnetcore-10.0)

Thứ tự middleware cụ thể phải được kiểm chứng trong host ứng dụng: routing, CORS, authentication, authorization và endpoint conventions của Serenity/OpenIddict cần hoạt động cùng nhau. API chọn bearer scheme tường minh, còn login/admin dùng cookie; không đổi global default một cách làm cookie trở thành lối vào API hoặc bearer phá trang đăng nhập.

Phân loại route trước khi cấu hình antiforgery: cookie action giữ bảo vệ CSRF; protocol endpoint/bearer API có ngoại lệ được xác định ở phạm vi đúng. Tắt đường skip bằng header dùng chung theo lifecycle và kiểm tra request có cả cookie/bearer, request chỉ có cookie và `X-CSRF-SKIP: true`. Không disable antiforgery toàn host.

CORS chỉ mở origins cần cho client trình duyệt. Cấu hình development và production tách riêng. Route health, diagnostic, admin, demo, dynamic script và static file phải được inventory; không coi tất cả route ngoài `/api/v1` tự động vô hại.

## 6. Migration và bootstrap

Giữ hai luồng sở hữu schema rõ ràng:

1. Migration của Serene/ứng dụng quản lý schema người dùng, quyền, membership, business Row và security guard thuộc miền ứng dụng.
2. EF Core migration của `AuthDbContext` quản lý schema OpenIddict và extension có chủ ý thuộc context đó.

Không để hai bộ migration cùng tạo/sửa một table. Không dùng việc “tạo lại database” trong ví dụ khởi đầu của một thư viện làm chiến lược upgrade production. Official OpenIddict EF integration cần tạo các entity tương ứng trong database; dự án chọn migration có lịch sử và artifact để review. Nguồn: [OpenIddict EF Core integration][oidc-ef].

Mỗi release có migration plan gồm schema trước/sau, thứ tự áp dụng, thời gian khóa dự kiến, kiểm tra tiền điều kiện, backup và tiêu chí dừng. Migration chạy bằng một tác vụ có chủ sở hữu, không để nhiều replica cùng race migration lúc startup. Lựa chọn chạy thủ công có kiểm soát hay một deployment job cụ thể được chốt khi chọn môi trường.

Bootstrap gồm client registrations/scopes cần thiết và tài khoản quản trị ban đầu theo cơ chế an toàn đã thiết kế. Chạy lặp không tạo trùng client hoặc đổi secret ngoài ý muốn. Không tạo tài khoản demo, mật khẩu mặc định hay cấp superadmin theo email đoán được. Cơ chế cấp và luân chuyển credential bootstrap phải có bằng chứng audit mà không ghi bí mật vào log.

Một transaction Serenity không tự bao gồm transaction EF Core. Những sự kiện như đổi/reset mật khẩu, vô hiệu hóa tài khoản hoặc thu hồi mọi phiên cần ghi security guard trong miền có thẩm quyền trước khi báo thành công; cleanup OpenIddict có thể retry theo lifecycle. Trong trạng thái cleanup pending, API/refresh vẫn phải bị chặn nếu guard yêu cầu. Nếu không ghi được trạng thái chặn, trả lỗi rõ ràng; không thông báo thu hồi hoàn tất.

Khi chuyển môi trường proof từ SAPI-01B lên 01C, dừng các host 01B trước khi chạy `--migrate`. Lệnh áp dụng Default migrations trước, rồi áp dụng `AuthDbContext` migrations khi bật cấu hình proof. Cả hai context dùng cùng kết nối Default SQL Server. Khi đổi authorization code, transaction phát hành giữ khóa đọc trên revision của user và phiên trình duyệt cho tới lúc ghi xong family.

Client đăng nhập lại sau lần nâng cấp này. Migration đưa các family cũ thiếu revision vào hàng đợi cleanup. Cookie, code và token cấp trước 01C thiếu dữ liệu binding mà host mới yêu cầu. Chỉ phục vụ traffic sau khi toàn bộ host đã chuyển phiên bản. Duy trì trạng thái thu hồi đã commit khi xử lý sự cố sau cutover.

Dùng `UserCredentials.SetPassword` cho reset từ mã tin cậy. Kết nối SQL quản trị cập nhật trạng thái tài khoản cần các tùy chọn SET của filtered index, gồm `QUOTED_IDENTIFIER ON`. Với `sqlcmd`, dùng cờ `-I`.

## 7. Signing key, encryption key và Data Protection

OpenIddict phân biệt signing credential và encryption credential; ASP.NET Core Data Protection có key ring riêng. Baseline JWT của dự án không tự chuyển sang Data Protection token format. Cấu hình key ring cookie không thay cho việc lưu khóa ký/giải mã OpenIddict. Nguồn: [OpenIddict credentials][oidc-keys].

Baseline production cần:

- Khóa/certificate được giữ qua restart, deploy và thay host; không dùng ephemeral key trong production.
- Cấp quyền đọc/ghi đúng identity của host; có cơ chế bảo vệ secret khi lưu và khi backup.
- Tách môi trường và không dùng certificate HTTPS như một cách gộp ngầm mọi loại credential.
- Một danh sách khóa đang hoạt động, khóa chỉ dùng xác minh/giải mã token cũ và thời điểm được phép loại bỏ.
- Kế hoạch mất/lộ khóa nêu rõ khi nào phải buộc tất cả phiên đăng nhập lại; không chỉ ghi “rotate key”.

Key rotation bình thường phải giữ credential cũ đủ lâu cho mọi token còn hợp lệ cần nó, gồm refresh token có absolute deadline tối đa 30 ngày và các artifact khác theo cấu hình, cộng khoảng đệm được chọn. Không lấy TTL access token 5 phút làm lý do xóa encryption key có thể còn cần cho refresh token. Mốc xóa dựa trên token lifetime thực tế và bằng chứng rollover, không chỉ ngày certificate hết hạn.

Data Protection key ring cần persistence, application discriminator và quyền truy cập được quản lý nhất quán. Việc mã hóa key ring khi lưu không thay cho hạn chế quyền tạo/ghi vào kho. Khi scale nhiều instance, các instance thuộc cùng ứng dụng/môi trường phải có cấu hình tương thích và quyền truy cập kho phù hợp. Nguồn: [ASP.NET Core Data Protection configuration][data-protection].

Proof `04A` phải phát hành token/cookie, restart hoặc thay container, xác nhận phần còn hợp lệ tiếp tục đúng policy, phần đã thu hồi vẫn bị từ chối và không có deadline nào bị kéo dài. Một server khởi động lại thành công nhưng mọi phiên vô tình mất hiệu lực chưa đạt proof duy trì phiên.

## 8. Health, telemetry và giới hạn vận hành

Health phân biệt process đang sống với khả năng phục vụ request an toàn. Readiness cần kiểm tra các phụ thuộc đủ để auth và nghiệp vụ hoạt động theo chính sách; response public không tiết lộ connection string, stack trace, server name nội bộ hoặc credential. Khi authoritative security state không đọc được, các API liên quan trả lỗi khả dụng `503`, không gán nhầm thành token sai `401` hoặc tiếp tục xử lý bằng cached allow.

Các tín hiệu tối thiểu để vận hành:

| Nhóm | Tín hiệu cần quan sát |
| --- | --- |
| API | Request rate, latency, status theo operation; timeout và số lần chạm paging/request limit |
| Authentication | Thành công/thất bại code exchange/refresh; lỗi PKCE/client/redirect; refresh replay và session bị chặn |
| Revocation | Đã commit guard, cleanup pending, retry thất bại, tuổi của tác vụ pending |
| Database | Lỗi kết nối, transaction rollback, deadlock và migration duration theo mức cần thiết |
| Credential | Thời hạn certificate, thất bại đọc key, kết quả lần rollover gần nhất |
| Storage/cleanup | Sức chứa, lỗi upload/download, orphan file và cleanup nếu tính năng được mở |

Audit ghi loại sự kiện, thời điểm UTC, actor/target tối thiểu, correlation ID và kết quả. Không log bearer/refresh token, code, verifier, mật khẩu/hash, cookie hoặc request body chứa dữ liệu nhạy cảm. Device label, user-agent và input người dùng là dữ liệu không đáng tin, cần được xử lý an toàn khi hiển thị log.

Retention của log, token tombstone, phiên hết hạn, audit và file tạm cần con số cùng người sở hữu trước production. Cleanup không được xóa bằng chứng thu hồi còn cần để từ chối một token/family có thể được sử dụng. Căn cứ tính hạn gồm absolute deadline, clock skew và yêu cầu điều tra đã chọn; không để một tác vụ dọn dữ liệu vô tình phục hồi quyền truy cập.

Các ngưỡng rate limit, timeout, số kết nối và kích thước upload còn phụ thuộc dữ liệu/tải thực tế. Chúng được đo và chốt khi triển khai, không công bố một năng lực throughput hoặc SLA khi chưa có load test phù hợp.

## 9. Quy trình triển khai lần đầu

1. Hoàn tất `00A` và lock manifest; lưu bằng chứng restore/build cùng nguồn seed thật, package graph và inventory license/routes.
2. Chuẩn bị môi trường, database thật, public issuer, TLS, persistent keys, Data Protection và storage cần thiết; kiểm tra cấu hình và quyền.
3. Review, backup theo tình huống và áp dụng migration đúng thứ tự; bootstrap client/scope/admin theo cơ chế đã chốt.
4. Tạo artifact từ source đã khóa; ghi commit, dependency lock, schema version, runtime, migration và hash artifact. Không build lại âm thầm trên máy production bằng dependency floating.
5. Khởi động host trong môi trường kiểm chứng; xác minh readiness, discovery, login, bearer scheme, `/me`, một CRUD thật và lỗi permission.
6. Chạy contract và lifecycle acceptance theo release scope, gồm cookie-only bị từ chối, CSRF route cookie, refresh/revocation và paging limits.
7. Restart host với cùng persistent state và chạy proof `04A`; chỉ mở traffic tương ứng khi đạt điều kiện phát hành.

Tài liệu hiện tại không có lệnh publish “đã dùng thành công”. Khi project thực tế tồn tại, runbook phải bổ sung lệnh chính xác, path artifact, service/image name và kết quả chạy từ môi trường đó. Lệnh mẫu có placeholder không được ghi vào evidence như một lần deploy thật.

## 10. Backup, restore và sự cố

Backup bao phủ business/user store, OpenIddict store, security guard, credentials/Data Protection và file bền vững nếu có. Các phần phải được phục hồi nhất quán; chỉ backup bảng nghiệp vụ mà bỏ trạng thái xác thực và key material không đủ để chứng minh phục hồi dịch vụ.

| Tình huống | Cách xử lý thiết kế | Proof cần có |
| --- | --- | --- |
| Restart/deploy bình thường | Giữ database và keys; load đúng config; không reset TTL hoặc family origin | Phiên hợp lệ hoạt động, phiên thu hồi vẫn bị chặn |
| OpenIddict cleanup lỗi sau khi guard đã commit | Giữ deny từ guard; retry cleanup có kiểm soát, báo telemetry pending | Access/refresh đều không qua được trong khoảng pending |
| Không đọc được guard/token store bắt buộc | Dừng thao tác phụ thuộc, trả lỗi khả dụng; khôi phục phụ thuộc | Không ghi nghiệp vụ hoặc cấp token khi authority unavailable |
| Ghi guard thất bại | Không báo thu hồi/đổi trạng thái bảo mật hoàn tất | Response và audit phân biệt chưa commit với cleanup pending |
| Restore database từ backup cũ | Đánh giá trạng thái thu hồi có thể bị lùi; trước mở traffic áp dụng cơ chế bắt buộc phiên mới nếu không chứng minh được tính đầy đủ | Token/cookie đã thu hồi trước sự cố không được sống lại |
| Mất/lộ signing hoặc encryption key | Thực hiện incident plan và thay credential theo phạm vi ảnh hưởng; buộc đăng nhập lại khi cần | Credential cũ không cấp quyền ngoài chính sách sau phục hồi |
| Migration lỗi | Dừng rollout, giữ traffic theo trạng thái an toàn; phục hồi/forward-fix từ plan đã kiểm chứng | Không chạy binary trên schema không tương thích |

Restore từ backup cũ đặc biệt nguy hiểm với revoke state: backup có thể chứa một session/token từng hợp lệ nhưng đã bị thu hồi sau thời điểm backup. `04A` phải chọn và chứng minh recovery epoch hoặc cơ chế vô hiệu hóa toàn bộ phiên cũ tương đương, có state không bị quay lùi cùng backup. Nếu chưa có bằng chứng này, không mở lại traffic với giả định chữ ký token còn đúng là đủ. Cùng nguyên tắc áp dụng cho cookie cũ có thể xin code mới.

RPO, RTO, lịch backup, thời gian lưu backup và mục tiêu sẵn sàng chưa được chọn. Cần chốt theo yêu cầu sản phẩm và hạ tầng thật, sau đó diễn tập restore để đo. Việc ghi tài liệu này không phải bằng chứng đã đạt RPO/RTO nào.

## 11. Chiến lược nâng cấp

Nâng cấp framework, template, OpenIddict, EF Core/provider và generator là các thay đổi cần đánh giá riêng. Không trộn toàn bộ vào một release rồi chỉ kiểm tra trang chủ mở được.

Quy trình `04B`:

1. Ghi candidate version/commit, release notes, migration guide và phạm vi thay đổi dependency. Kiểm tra lại license/package graph khi thêm hoặc thay dependency.
2. Diff các extension point đang dùng: membership policy/session bridge, Row/converter, ServiceEndpoint/binding/UoW, permission, token validation và refresh/revocation behavior.
3. Áp dụng thay đổi trong mã ứng dụng; giữ NuGet nguyên bản và xác nhận số patch core bằng 0. Nếu API extension đổi, sửa adapter tại biên tương ứng.
4. Restore/build ở runtime được pin; chạy integration với SQL Server thật và migration từ schema đang được hỗ trợ, không chỉ database trắng.
5. So sánh OpenAPI, wire snapshots và status/header. Sinh/compile SDK để phát hiện drift, rồi chạy cả client cũ trong cửa sổ hỗ trợ và client mới.
6. Phát hành token trước upgrade, nâng host, rồi kiểm tra token còn hợp lệ, token bị thu hồi, refresh rotation, absolute deadline, restart và key rollover.
7. Chọn phương án rollout/rollback phù hợp với schema. Dùng thay đổi schema tương thích theo giai đoạn khi cần giữ binary cũ; không hứa rollback binary nếu migration đã phá tương thích.
8. Lưu evidence, cập nhật contract/ADR/runbook và chỉ đánh dấu compatible khi các tiêu chí bắt buộc đạt.

Một package patch vẫn có thể ảnh hưởng serializer, generated client, middleware hoặc logic thu hồi. Ngược lại, đổi version backend không tự buộc frontend redeploy nếu contract còn tương thích. Quyết định release dựa vào bằng chứng, không chỉ SemVer của dependency.

## 12. Kiểm chứng và CI dự kiến

Chưa tạo workflow ứng dụng trong đợt tài liệu. CI sau khi có source được thiết kế quanh những rủi ro đã xác định, không tạo nhiều job lặp lại để thay thế proof thực tế.

| Cổng | Kiểm tra bắt buộc | Giới hạn của bằng chứng |
| --- | --- | --- |
| Tài liệu hiện tại | Encoding/newline theo `.editorconfig` và `.gitattributes`, link nội bộ, tính nhất quán quyết định, trạng thái `NOT_VERIFIED` | Không chứng minh ứng dụng build/chạy |
| `00A` | Restore/build pin thật; dependency/license/seed manifest | Build thành công chưa chứng minh login/DB |
| `00B`/`01A–01C` | HTTP integration, store thật, policy user/session, race/replay/lost ACK và failure injection | Mock store không thay proof transaction/concurrency |
| `02A`/`02B` | Native binding/UoW, error mapping/header, serializer và OpenAPI; SDK compile | File OpenAPI hợp lệ cú pháp chưa chứng minh wire khớp |
| `02C`/`03A` | Limits, lookup/file khi mở, Warehouse CRUD và data isolation | Test List đơn lẻ chưa chứng minh Retrieve/Update/Delete an toàn |
| `03B` | Hai client độc lập chạy acceptance | Một demo UI không thay contract tests |
| `04A` | Publish/start trên môi trường đích, restart, backup/restore, key rotation và security outage | Đọc tài liệu Linux hoặc mở process không thay bằng chứng này |
| `04B` | Migration từ bản hỗ trợ, compatibility với client cũ, token trước/sau upgrade | Database trắng và token mới không bao phủ upgrade |

Database in-memory/SQLite có thể hỗ trợ unit test cục bộ nếu phù hợp, nhưng không thay integration SQL Server thật đối với locking, transaction, schema/provider và cạnh tranh refresh. Secret cho CI do môi trường cấp; evidence che dữ liệu nhạy cảm và có thời gian, version, lệnh thực tế, exit status cùng log kết quả.

## 13. Quyết định còn phải chốt

- Exact SDK/runtime, NuGet/provider/generator pin và nguồn seed được xác minh ở `00A`.
- Hạ tầng production, database version/edition/license, TLS/domain, một hay nhiều instance và secret/key store.
- Physical database/schema layout của `AuthDbContext`, quyền migration/runtime và thứ tự migration.
- Cơ chế recovery epoch/force reauthentication sau restore, retention và thời gian giữ key/token tombstone.
- RPO/RTO, giới hạn tải, rate limit, log retention và người sở hữu cảnh báo.
- Phạm vi upload/export/admin thực sự mở và các chi phí license/storage đi kèm.
- Cửa sổ hỗ trợ client cũ, quy trình rollout/rollback và ngưỡng để từ chối một upgrade.

Các mục này không thay đổi hướng kiến trúc đã chọn. Chúng là đầu vào triển khai còn thiếu và phải trở thành cấu hình hoặc bằng chứng cụ thể trước khi phát hành phần liên quan.

## Nguồn tham chiếu

[serenity-source]: https://github.com/serenity-is/Serenity/tree/96f7432b8a8616bc545c010dcc47346d38a6c21b
[serenity-license]: https://github.com/serenity-is/Serenity/blob/96f7432b8a8616bc545c010dcc47346d38a6c21b/LICENSE.md
[serenity-readme]: https://github.com/serenity-is/Serenity/blob/96f7432b8a8616bc545c010dcc47346d38a6c21b/README.md
[openiddict-source]: https://github.com/openiddict/openiddict-core/tree/101aeb482264eed64c1b4b34bf8be11a50ff826b
[oidc-ef]: https://documentation.openiddict.com/integrations/entity-framework-core.html
[oidc-keys]: https://documentation.openiddict.com/configuration/encryption-and-signing-credentials.html
[oidc-aspnet]: https://documentation.openiddict.com/integrations/aspnet-core.html
[data-protection]: https://learn.microsoft.com/en-us/aspnet/core/security/data-protection/configuration/overview?view=aspnetcore-10.0
[linux-hosting]: https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/linux-nginx?view=aspnetcore-10.0
