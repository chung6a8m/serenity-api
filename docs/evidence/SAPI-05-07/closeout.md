# Closeout SAPI-05–07 — Managed clients và Administration API

Ngày 05/12/2026 ICT. Branch stack bắt đầu tại `68eaf919149a90fbe4e7632d26b390577f194852` trên checkout hiện tại. Các increment đi theo thứ tự trong [kế hoạch](../../superpowers/plans/2026-12-05-managed-clients-and-administration.md). Mỗi ID có kết quả và phạm vi proof trong hồ sơ liên kết. [Ma trận nghiệm thu](../../verification/managed-clients-and-administration-acceptance.md)

| Increment | Trạng thái và bằng chứng |
| --- | --- |
| 05A, 05B | `LOCAL_VERIFIED` · [10 ID về managed clients và SDK](../SAPI-05/closeout.md) |
| 06A | `LOCAL_VERIFIED` · [6 ID về capabilities](../SAPI-06/closeout.md) |
| 07A–07E | `LOCAL_VERIFIED` · [30 ID về quản trị, packed SDK và vận hành](../SAPI-07/closeout.md) |
| CI GitHub | `NOT_VERIFIED`. SQL gate hiện gặp lỗi hạ tầng GitHub; dùng SQL Server laptop theo quyết định chủ dự án. Pin image CI giữ nguyên khi chưa xác minh provenance. |

Managed Web/Native và API dùng một host, identity/quyền Serene và official OpenIddict stores. Contract 1.7.0 có 30 operation. App diff có 0 patch Serenity core. Hai package được cài local trong proof. Trạng thái triển khai là draft PR stack.

## Bàn giao

- Triển khai host trước SDK, chạy migrate rồi plan/apply registration. Khi nâng từ singular, giữ client ID/callback và thông báo đăng nhập lại khi family chưa bind. [Registry runbook](../../operations/managed-clients.md) · [Client rollout](../../contracts/client-integration.md)
- Kiểm readiness bằng runtime principal và cấp phát root offline khi bật administration. Khi restore, đối chiếu security events sau backup, dùng gate offline để thu hồi phiên và tăng generation cho cả tombstones có trong backup. [Hợp đồng admin](../../contracts/administration-api.md) · [Runbook phục hồi](../../operations/sapi-04a-recovery.md)
- Native 503 SQL/Kestrel đã có evidence 05B. Mất ACK refresh Native qua Kestrel và vault, source mutants username/CSRF, và diễn tập trên topology đích vẫn ở backlog baseline. [Backlog gốc](../../operations/sapi-04b-handoff.md#backlog-kỹ-thuật)
