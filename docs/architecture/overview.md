# Kiến trúc serenity-api

| Thuộc tính | Giá trị |
|---|---|
| Ngày baseline | 2026-12-04, Asia/Bangkok |
| Trạng thái tài liệu | `DOCS_BASELINED` |
| Trạng thái triển khai | [SAPI-00 `CLOSED`](../evidence/SAPI-00/closeout.md); proof đọc, chưa phải production acceptance |
| Kiến trúc đã chọn | Một ASP.NET Core host trên .NET 10, tổ chức theo module |
| Upstream | Serenity/Serene source tại tag `10.12.0`, commit `96f7432b8a8616bc545c010dcc47346d38a6c21b` |
| Mục tiêu thay đổi upstream | `0` patch Serenity core; đã đạt trong phạm vi SAPI-00 |

## 1. Mục tiêu và giới hạn

`serenity-api` cung cấp backend cho client phát triển độc lập, đồng thời tái sử dụng cơ chế dữ liệu, CRUD, người dùng, vai trò và quyền của Serenity/Serene. Client gọi HTTP/JSON và OAuth/OIDC; không cần nạp `@serenity-is/corelib`, chạy trang admin hay biết cơ chế `DynamicData` để sử dụng API.

Baseline giữ một host để giảm số thành phần vận hành. Host chứa business API, OpenIddict authorization server và validation, giao diện đăng nhập tối thiểu, cùng module admin khi cần. Đây là ranh giới module trong ứng dụng; chưa phải yêu cầu tách thành nhiều process, nhiều service hay nhiều database vật lý.

**Giao diện đăng nhập tối thiểu là bắt buộc.** Authorization Code cần một nơi để người dùng xác thực và tạo phiên cookie của authorization server. Tắt admin không đồng nghĩa tắt toàn bộ MVC, cookie hoặc `/Account/Login`. Cookie phục vụ tương tác đăng nhập/admin; business API phải yêu cầu bearer hợp lệ. Serene hiện thực cookie login trong `AccountPage` và đăng ký cookie trong `Startup`; đây là điểm xuất phát để ứng dụng tích hợp, chưa phải OpenIddict server hoàn chỉnh.[^serene-auth]

Các quyết định nền nằm ở [ADR-001](../decisions/ADR-001-serenity-reuse.md), [ADR-002](../decisions/ADR-002-authentication.md), [ADR-003](../decisions/ADR-003-independent-api-contract.md). Những lựa chọn triển khai còn mở được theo dõi ở [owner-decisions](../decisions/owner-decisions.md).

## 2. Sơ đồ thành phần

```mermaid
flowchart TB
    Client["Client độc lập"]
    subgraph Host["ASP.NET Core host · .NET 10"]
        Auth["OpenIddict + Auth UI bắt buộc"]
        API["Business API · bearer"]
        Admin["Admin UI tùy chọn · cookie"]
        Handlers["Serenity handlers + DAL"]
    end
    Users["Serene users, roles, permissions"]
    Business["Business tables"]
    AuthStore["OpenIddict stores · AuthDbContext"]
    Client -->|"Authorization Code + PKCE"| Auth
    Client -->|"HTTP/JSON + bearer"| API
    Auth --> Users
    Auth --> AuthStore
    API --> Handlers
    Admin --> Handlers
    Handlers --> Users
    Handlers --> Business
```

OpenIddict validation nằm trong cùng host với server và được cấu hình qua `UseLocalServer()`. API vẫn phải chọn validation scheme và policy rõ ràng cho endpoint của mình. Việc các thành phần dùng chung process không biến cookie của admin thành credential được chấp nhận trên business API.[^oid-validation]

## 3. Ranh giới sở hữu

| Thành phần | Tái sử dụng | Phần ứng dụng phải sở hữu |
|---|---|---|
| Serenity framework | Package upstream, Rows, handlers, behaviors, DAL, abstractions | Cấu hình, đăng ký DI, handler/behavior mở rộng trong module ứng dụng |
| Serene template | Cấu trúc ứng dụng, user/role/permission model và dịch vụ mẫu | Bản seed được truy vết nguồn; thay đổi đăng nhập, migration, module và vận hành |
| OpenIddict | Server, validation, managers, official EF Core stores | Protocol endpoints, client registration, claim mapping, policy và cấu hình khóa |
| Business API | `ServiceEndpoint`, async handlers và Rows cho CRUD phù hợp | Routes, DTO công khai, authorization, OpenAPI, lỗi và compatibility |
| Auth UI | Cookie login của ứng dụng dựa trên Serene | Giao diện tối thiểu và tích hợp với authorization flow |
| Admin UI | Các module quản trị thực sự cần | Bật/tắt module, quyền và route cookie riêng |
| Client/SDK | OAuth/OIDC và HTTP/JSON chuẩn | Client độc lập, token handling và SDK được sinh từ contract đã kiểm chứng |

Serenity core được tiêu thụ bằng package. Không đưa source framework vào solution để sửa nóng, không đổi package của upstream thành bản nội bộ cùng tên. Source được dùng làm bằng chứng đọc hiểu và để so sánh khi nâng cấp. Serene là template ứng dụng; sửa code đã sinh/seed trong repository này là thay đổi thuộc ứng dụng, cần ghi provenance nhưng không tự động là fork Serenity core.[^template-and-packages]

Không suy ra danh sách package hiện hành từ namespace. Ở baseline này, các project server chính là `Serenity.Net.Core`, `Serenity.Net.Services` và `Serenity.Net.Web`; `Data` và `Entity` là các vùng source trong Services. Cần kiểm tra package graph thực tế trước khi pin, không thêm `Serenity.Net.Data`/`Serenity.Net.Entity` chỉ vì tài liệu cũ hoặc namespace trùng tên.[^packages]

## 4. Mô hình dữ liệu

| Vùng dữ liệu | Chủ sở hữu mô hình và migration | Cơ chế truy cập |
|---|---|---|
| Users, roles, user roles, permissions | Module ứng dụng phát sinh từ Serene | Serenity DAL và dịch vụ user/permission hiện hữu |
| Business tables | Module nghiệp vụ | Serenity Rows, handlers và DAL |
| OpenIddict applications, authorizations, scopes, tokens | Module authentication | Official OpenIddict EF Core stores qua `AuthDbContext : DbContext` |
| Session/security state của ứng dụng | Module authentication | Mô hình, migration và adapter được xác định trong auth lifecycle |

`AuthDbContext` không bắt buộc kế thừa `IdentityDbContext`. OpenIddict hỗ trợ một `DbContext` thông thường cho stores của nó; vì vậy thêm OpenIddict không tạo yêu cầu chuyển users hiện có sang ASP.NET Core Identity.[^oid-ef]

Quyền sở hữu tách biệt kể cả khi dùng chung database vật lý. Một migration không được vô tình tạo, xóa hay sửa bảng thuộc subsystem khác. Provider, schema/prefix và thứ tự chạy migration được chốt trước triển khai theo [deployment-and-upgrades](../operations/deployment-and-upgrades.md). Không mặc định có transaction nguyên tử xuyên Serenity `IUnitOfWork` và EF Core `AuthDbContext`; nghiệp vụ nào cần phối hợp hai vùng phải mô tả và kiểm chứng riêng.

## 5. Authentication và authorization

Có bốn bước độc lập trong một request business API:

1. OpenIddict validation xác minh access token theo cấu hình của API.
2. Adapter ứng dụng ánh xạ subject ổn định vào user hiện hành, kiểm tra trạng thái user/session theo [authentication-lifecycle](../security/authentication-lifecycle.md).
3. Policy API kiểm tra audience/scope và lựa chọn bearer scheme; Serenity kiểm tra permission key phù hợp với thao tác.
4. Handler/behavior áp dụng ràng buộc truy cập từng bản ghi, tenant hoặc owner nếu module cần.

`sub` phải ánh xạ tới user ID ổn định. Principal mà Serenity sử dụng cần `ClaimTypes.NameIdentifier` và `Identity.Name` là username canonical hiện hành. Đây không phải hai tên thay thế tùy ý: `GetIdentifier()` đọc `NameIdentifier`, còn các helper lấy user definition tại baseline có đường tra theo `Identity.Name`. Chỉ phát `sub` trong JWT mà không kiểm chứng mapping không đủ.[^claims]

`ServiceAuthorizeAttribute` là `IResourceFilter`. Nó kiểm tra principal/permission đang có và mặc định trả service error `NotLoggedIn` hoặc `AccessDenied` với HTTP `400`; nó không chọn authentication scheme. Vì vậy `[ServiceAuthorize]` không thay thế bearer policy. Status/error công khai phải theo [API contract](../contracts/api-contract.md), được adapter ứng dụng xử lý và test, giữ nguyên upstream.[^service-authorize]

Permission attribute theo Row/type và permission key không tự động chứng minh quyền đọc một record cụ thể. Scope OAuth, role, permission nghiệp vụ và quyền theo record có mục đích khác nhau; không dùng một lớp làm bằng chứng cho lớp còn lại. Các đường list, retrieve, create, update, delete và lookup liên quan đều phải có bằng chứng khi module có tenant/owner boundary.

Vòng đời access/refresh token, revoke, đổi mật khẩu/quyền, logout, session, cache invalidation, browser storage, CSRF, CORS và key rotation chỉ được định nghĩa tại [authentication-lifecycle](../security/authentication-lifecycle.md). Tài liệu kiến trúc này không tạo bộ policy số liệu thứ hai.

## 6. Business API và contract

CRUD đơn giản ưu tiên `ServiceEndpoint` cùng async handlers/Rows native. Điều này tận dụng validation, transaction và behaviors sẵn có, đồng thời giữ payload có thể gọi bằng HTTP client bất kỳ. Các thao tác `/api/v1/me`, sessions, commands hoặc bề mặt cần ổn định lâu dài dùng DTO do ứng dụng sở hữu. Không áp một lớp mapping DTO trung gian cho mọi Row nếu chưa có nhu cầu contract cụ thể.

Client độc lập không đồng nghĩa mọi response phải thoát khỏi cấu trúc Serenity. Client có thể hiểu một JSON envelope đã công bố mà không nạp runtime Serenity. Hợp đồng phải nói rõ pagination, criteria được phép, field selection, nullability, casing, dates, numeric IDs, lỗi và schema, không chỉ liệt kê route.

`RowJsonConverter` có hành vi serialization riêng. OpenAPI sinh bằng reflection trên C# properties chưa phải bằng chứng schema khớp JSON thực tế. Acceptance phải so sánh payload chạy thật với schema và biên dịch/chạy SDK độc lập không phụ thuộc corelib.[^row-json]

`/DynamicData/UserData` không được nhận là `/me` mặc định. Upstream có đường JSON `DynamicData`, nhưng `UserDataScript` cho phép anonymous và có cấu trúc/cache phục vụ UI. `CacheDuration = -1` không tự chứng minh response HTTP có `Cache-Control: no-store`. Ứng dụng sở hữu endpoint `/api/v1/me` với bearer, DTO và cache policy được kiểm chứng.[^dynamic-data]

Xem [API contract](../contracts/api-contract.md) và [client integration](../contracts/client-integration.md) để biết quy tắc công khai chi tiết.

## 7. Async và lifetime DI

Baseline upstream có async request handlers và các hooks tương ứng, ví dụ `PrepareQueryAsync`, `ApplyFiltersAsync`, `OnBeforeExecuteQueryAsync`. Khi chọn async handler, extension phải đi theo lifecycle async của đúng phiên bản. Không suy ra rằng override hook đồng bộ cũ sẽ chạy trên đường async mới; kiểm chứng điểm mở rộng đã dùng.[^async]

`AddServiceHandlers` đăng ký `IRequestContext` mặc định dưới dạng singleton. `DefaultRequestContext` đọc principal thông qua accessor thay vì giữ user cố định. Adapter singleton không được capture `AuthDbContext`, session repository scoped hoặc principal của một request trong constructor. Nếu cần scoped dependency, resolve theo request qua điểm mở rộng phù hợp hoặc cung cấp implementation `IRequestContext` riêng; kiểm chứng DI và request đồng thời.[^request-context]

## 8. Tiêu chí giữ kiến trúc đơn giản

- Một host và số module tối thiểu đủ cho use case đầu tiên.
- Package upstream được pin; application-owned adapter/handler được ưu tiên trước mọi đề xuất patch core.
- Không thêm framework mediator, event bus, generic repository hoặc abstraction bao quanh mọi API chỉ để tạo sẵn tầng.
- Không viết OpenIddict stores bằng Serenity DAL trong baseline; dùng integration EF Core được upstream duy trì.
- Không mặc định cần StartSharp/Pro. Việc public source có interface không chứng minh đã có concrete store, UI hay license cho tính năng thương mại.
- Tách service, đổi ORM diện rộng hoặc thay user model chỉ khi có yêu cầu và ADR mới.

## 9. Bằng chứng cần có trước triển khai đầy đủ

Các kết luận nguồn được phân loại tại [upstream-baseline](../references/upstream-baseline.md). [SAPI-00A](../evidence/SAPI-00A/closeout.md) ghi kết quả restore, build, host và migration membership. [SAPI-00B](../evidence/SAPI-00B/closeout.md) kiểm chứng luồng token và ranh giới bearer/cookie. [SAPI-00C](../evidence/SAPI-00C/closeout.md) kiểm chứng JSON, OpenAPI thí điểm và hai client đọc độc lập. SDK sinh từ contract và các ranh giới dữ liệu của module sản phẩm vẫn ở các increment sau.

Mục tiêu `0` patch core chỉ được coi là chứng minh sau khi các proof tương ứng trong [acceptance matrix](../verification/acceptance-matrix.md) đạt, gồm: host/packages tương thích, login vẫn chạy khi admin tắt, bearer không nhận cookie thay thế, principal tương thích Serenity, một CRUD dùng handler native và một SDK độc lập thực thi contract. Nếu proof thất bại, ghi bằng chứng và xem xét lại ADR; không đổi nhãn thành công bằng việc bỏ tiêu chí.

Thứ tự thực hiện nằm tại [roadmap](../roadmap/increments.md). Các ranh giới còn lại được kiểm chứng trong các increment kế tiếp.

[^serene-auth]: [Serene Startup](https://github.com/serenity-is/Serenity/blob/96f7432b8a8616bc545c010dcc47346d38a6c21b/serene/src/Serene.Web/Initialization/Startup.cs), [AccountPage](https://github.com/serenity-is/Serenity/blob/96f7432b8a8616bc545c010dcc47346d38a6c21b/serene/src/Serene.Web/Modules/Membership/Account/AccountPage.cs).
[^oid-validation]: [OpenIddict: Implementing token validation in your APIs](https://documentation.openiddict.com/guides/getting-started/implementing-token-validation-in-your-apis.html).
[^template-and-packages]: [Serene project](https://github.com/serenity-is/Serenity/blob/96f7432b8a8616bc545c010dcc47346d38a6c21b/serene/src/Serene.Web/Serene.Web.csproj), [upstream README](https://github.com/serenity-is/Serenity/blob/96f7432b8a8616bc545c010dcc47346d38a6c21b/README.md).
[^packages]: [Core project](https://github.com/serenity-is/Serenity/blob/96f7432b8a8616bc545c010dcc47346d38a6c21b/src/core/Serenity.Net.Core.csproj), [Services project](https://github.com/serenity-is/Serenity/blob/96f7432b8a8616bc545c010dcc47346d38a6c21b/src/services/Serenity.Net.Services.csproj), [Web project](https://github.com/serenity-is/Serenity/blob/96f7432b8a8616bc545c010dcc47346d38a6c21b/src/web/Serenity.Net.Web.csproj).
[^oid-ef]: [OpenIddict: Entity Framework Core integration](https://documentation.openiddict.com/integrations/entity-framework-core.html).
[^claims]: [DefaultUserClaimCreator](https://github.com/serenity-is/Serenity/blob/96f7432b8a8616bc545c010dcc47346d38a6c21b/src/core/Authorization/DefaultUserClaimCreator.cs), [AuthorizationExtensions](https://github.com/serenity-is/Serenity/blob/96f7432b8a8616bc545c010dcc47346d38a6c21b/src/core/Authorization/AuthorizationExtensions.cs).
[^service-authorize]: [ServiceAuthorizeAttribute](https://github.com/serenity-is/Serenity/blob/96f7432b8a8616bc545c010dcc47346d38a6c21b/src/web/Mvc/Authorization/ServiceAuthorizeAttribute.cs).
[^row-json]: [RowJsonConverter](https://github.com/serenity-is/Serenity/blob/96f7432b8a8616bc545c010dcc47346d38a6c21b/src/services/Entity/Row/RowJsonConverter.cs).
[^dynamic-data]: [DynamicScriptMiddleware](https://github.com/serenity-is/Serenity/blob/96f7432b8a8616bc545c010dcc47346d38a6c21b/src/web/DynamicScript/DynamicScript/DynamicScriptMiddleware.cs), [UserDataScript](https://github.com/serenity-is/Serenity/blob/96f7432b8a8616bc545c010dcc47346d38a6c21b/serene/src/Serene.Web/Modules/Administration/User/UserDataScript.cs).
[^async]: [ListRequestHandlerAsync](https://github.com/serenity-is/Serenity/blob/96f7432b8a8616bc545c010dcc47346d38a6c21b/src/services/RequestHandlers/List/ListRequestHandlerAsync.cs), [ServiceEndpoint](https://github.com/serenity-is/Serenity/blob/96f7432b8a8616bc545c010dcc47346d38a6c21b/src/web/Mvc/ServiceEndpoints/ServiceEndpoint.cs).
[^request-context]: [ServiceCollectionExtensions](https://github.com/serenity-is/Serenity/blob/96f7432b8a8616bc545c010dcc47346d38a6c21b/src/services/RequestHandlers/Helpers/ServiceCollectionExtensions.cs), [DefaultRequestContext](https://github.com/serenity-is/Serenity/blob/96f7432b8a8616bc545c010dcc47346d38a6c21b/src/services/RequestHandlers/Repository/DefaultRequestContext.cs).
