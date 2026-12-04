# serenity-api

Web API trên .NET 10, tái sử dụng Serenity và Serene, phục vụ các client phát triển độc lập.

**Trạng thái: SAPI-00B đã kiểm chứng local.** Host .NET 10 có luồng đăng nhập Serene, OpenIddict Authorization Code + PKCE và Warehouse List qua bearer. Chạy theo [hướng dẫn bootstrap](docs/operations/bootstrap.md) và xem [hồ sơ SAPI-00B](docs/evidence/SAPI-00B/closeout.md).

## Quyết định nền

- Một ASP.NET Core host, chia module; Serenity phụ trách Rows, handlers, behaviors, transaction và quyền nghiệp vụ.
- Serenity framework `10.12.0`; Serene source lấy từ cùng commit được pin. Phiên bản package template được xác minh riêng, không suy ra từ phiên bản framework.
- OpenIddict Authorization Code + PKCE, JWT access token ngắn hạn và refresh token; giữ user/role/permission của Serene.
- Store chính thức của OpenIddict dùng một EF Core `AuthDbContext` riêng; dữ liệu nghiệp vụ tiếp tục dùng Serenity.
- Business API chọn bearer scheme rõ ràng; giữ một giao diện đăng nhập phía server và có thể dùng Serene administration.
- Client gọi HTTP/JSON qua hợp đồng được kiểm chứng, không bắt buộc dùng `@serenity-is/corelib`.
- Mục tiêu **0 patch Serenity core**; đây là mục tiêu cần chứng minh bằng prototype.

## Đọc theo thứ tự

| Tài liệu | Nội dung |
| --- | --- |
| [Quyết định của chủ dự án](docs/decisions/owner-decisions.md) | Phạm vi đã chấp thuận và các lựa chọn triển khai ban đầu |
| [Kiến trúc](docs/architecture/overview.md) | Ranh giới module, dependencies và chiến lược tái sử dụng |
| [Roadmap](docs/roadmap/README.md) | Thứ tự triển khai và trạng thái hiện tại |
| [Các increment](docs/roadmap/increments.md) | Mục tiêu, phạm vi, đầu ra và điều kiện hoàn thành từng bước |
| [Xác thực và vòng đời phiên](docs/security/authentication-lifecycle.md) | JWT, refresh, thu hồi, password hashing và account state |
| [API contract](docs/contracts/api-contract.md) | Routes, serialization, errors, quyền và giới hạn |
| [Client integration](docs/contracts/client-integration.md) | SPA, desktop, SDK và xử lý lỗi/refresh |
| [Acceptance matrix](docs/verification/acceptance-matrix.md) | Các tình huống nghiệm thu và trạng thái bằng chứng |
| [Evidence policy](docs/verification/evidence-policy.md) | Cách ghi nhận kết quả, provenance và giới hạn xác nhận |
| [Deployment và nâng cấp](docs/operations/deployment-and-upgrades.md) | Migration, khóa, restart, CI và compatibility |
| [Upstream baseline](docs/references/upstream-baseline.md) | Nguồn đã đối chiếu, phiên bản và các điểm chưa kiểm chứng |
| [Kế hoạch SAPI-00](docs/superpowers/plans/2026-12-04-sapi-00-proof.md) | Công việc cụ thể cho ba increment chứng minh kiến trúc |

## ADR

- [ADR-001: Tái sử dụng Serenity](docs/decisions/ADR-001-serenity-reuse.md).
- [ADR-002: Xác thực bằng OpenIddict](docs/decisions/ADR-002-authentication.md).
- [ADR-003: Hợp đồng cho client độc lập](docs/decisions/ADR-003-independent-api-contract.md).

## Baseline và các increment tiếp theo

**SAPI-00A** thiết lập host từ Serene source đã pin và toolchain tái lập. **SAPI-00B** chứng minh luồng đăng nhập → principal → quyền → Warehouse/List. [**SAPI-00C**](docs/evidence/SAPI-00C/closeout.md) chứng minh contract đọc Warehouse và luồng PKCE từ hai client độc lập.

Từng increment có PR riêng theo [AGENTS.md](AGENTS.md). Việc baseline tài liệu không đồng nghĩa một increment ứng dụng đã PASS hoặc môi trường production đã được nghiệm thu.

## Phạm vi repository

- Repo chính: [chung6a8m/serenity-api](https://github.com/chung6a8m/serenity-api).
- Bối cảnh dự án: `serenity-v10-api`.
- Tài liệu chính viết bằng tiếng Việt; API identifiers và tên lớp dùng tiếng Anh.
- Mọi thông tin kiểm chứng runtime được ghi theo commit cụ thể; không suy ra kết quả từ việc tài liệu đã được commit.

Repository này chưa công bố giấy phép riêng cho mã của chủ dự án. Khi đưa source từ upstream vào, giữ nguyên các thông báo giấy phép tương ứng; không mặc định gói Pro/StartSharp nằm trong phạm vi mã nguồn công khai.
