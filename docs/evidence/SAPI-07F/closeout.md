# SAPI-07F — Administration Security & Evidence Closure

Base `5794a1804355b59c0e85482589498e98f5601e1d`. Phần triển khai dùng checkout hiện tại. [Kế hoạch](../../superpowers/plans/2026-12-05-sapi-07f-administration-security-evidence.md) · [Ma trận](../../verification/managed-clients-and-administration-acceptance.md)

## Cơ chế được kiểm tra

Administration WriteGuard lấy application lock theo transaction, rồi kiểm managed client, account revision, token family và PermissionGeneration. Quyền trực tiếp và memberships của actor được load lại trong evaluator cô lập. Role permissions dùng cache theo generation. Membership, role grant và rename kiểm grant sources sau khi lấy khóa, gồm virtual `Role:<name>` và implication một cấp của Serenity.

Audit ghi delta theo key từ snapshot SQL đã khóa. Direct permissions lưu Inherit, Grant, Deny. Role permissions lưu Absent và Grant. Audit dùng cùng transaction với mutation, version và generation. Giới hạn SQL 2.700.000 byte đủ cho tối đa 2.000 delta trong một full replacement. Migration giữ audit cũ và không yêu cầu runtime principal có SELECT audit. [Runbook](../../operations/sapi-04b-handoff.md#nâng-cấp-audit-quyền-quản-trị)

Public IsActive giữ boolean của API 1.7.0. SQL/Serenity giữ representation nội bộ. [ADR](../../decisions/ADR-003-independent-api-contract.md#biểu-diễn-isactive-trong-administration)

## Kết quả kiểm chứng

`LOCAL_VERIFIED — READY_FOR_REVIEW` cho phạm vi trên laptop Windows với SQL Server thật và dữ liệu synthetic. Source đã kiểm chứng `b8411f88f29e75f92bd9faf2b13d230e32adffd4`. Các commit sau source proof chỉ cập nhật Markdown và manifest. [Draft PR #31](https://github.com/chung6a8m/serenity-api/pull/31)

| Hạng mục | Acceptance | Expected và actual | Kết quả | Artifact trong ZIP |
| --- | --- | --- | --- | --- |
| Authority của delegated actor | ACC-USER-007, ACC-MCLIENT-006 | Authority commit trước làm request đang chờ trả 403 AccessDenied/PermissionGrantDenied hoặc 401 NotLoggedIn tùy nhánh. Target giữ version/state và audit delta bằng 0. Mutation commit trước trả 200 và có đúng một audit. Request mới dùng cùng bearer bị từ chối sau commit authority. | PASS, 18 ca × 2 | `concurrency/authority-*.jsonl`, `concurrency/managed-authorization-*.jsonl`, TRX |
| Role và membership | ACC-ROLE-003, ACC-PERM-006 | Raw grant hoặc virtual role đổi trước, assignment không còn quyền nhận 403. Membership hợp lệ đi trước thì commit. Khi hai editor cùng RoleVersion, lệnh thứ hai trả 409 AdministrationVersionConflict. SQL xác nhận WAIT trên application lock. Version, generation và audit khớp lệnh đã commit. Implication một cấp có oracle riêng trong suite. | PASS, 6 ca × 2 | `concurrency/authority-*.jsonl`, TRX |
| Username tương đương | ACC-USER-001, ACC-USER-005 | Create/Create, Create/Rename, Rename/Rename cùng chờ SQL lock. Một 200, một 409 DuplicateUsername, một audit commit. Subject của người dùng giữ nguyên khi rename. Reserved name theo case/trim trả 403. Index normalized username thực thi uniqueness với collation SQL_Latin1_General_CP1_CI_AS trên fixture. | PASS, 4 ca × 2 | `concurrency/integrity-final-*.jsonl`, `sql/`, `http/` |
| User Delete và FK | ACC-USER-006 | 409 UserInUse giữ user, credential, revision, relationships, business link và phiên. Audit và cleanup intent không đổi. Gỡ FK cho phép Delete, dọn associations, thêm một audit và cleanup intent, bearer cũ trả 401. Cleanup của family chạy bất đồng bộ. | PASS, 1 ca × 2 | `sql/`, `http/`, TRX |
| Ma trận capability | ACC-ME-001–006 | 384 ô Warehouse (60 HTTP 200, 324 HTTP 403); 160 ô Administration và 4 ca payload/target/grant/Version. Đối chiếu 30 IDs từ OpenAPI, 6 kiểm tra sessions và 2 ca cookie-only/outage. Tổ hợp warehouse.write riêng cấp được bằng OAuth. No-store và cập nhật sau commit được kiểm tra. | PASS, 5 ca và hồi quy SQL/SDK | `capability-matrix/`, TRX |
| Audit delta | ACC-PERM-006, ACC-EXTOPS-001 | Đủ các chuyển đổi direct và role add/remove. Hai ca full replacement ghi đủ 2.000 delta với 2.342.002 và 2.340.002 byte. Lỗi audit trả 500 InternalError và giữ nguyên permission, Version, generation và audit. No-op giữ cả bốn. Upgrade giữ audit cũ và readiness nhận lại 200. | PASS, 6 ca và runtime-login readiness trong suite | `audit/audit-final.jsonl`, TRX |
| IsActive | ACC-USER-001, ACC-USER-002 | true/false hợp lệ, omitted giữ nguyên, null/0/1 trả 400 InvalidRequest và giữ version cũ. Public contract và SDK dùng boolean. | PASS, 1 ca × 2 | `http/`, TRX |
| Evidence bundle | ACC-EXTOPS-002, ACC-EXTOPS-003 | Archive có TRX, raw receipts, env, commands, expected/actual và checksum. Từng mục trong ZIP được đọc lại và so với SHA-256. | PASS | `manifest.json`, `checksums.sha256` |

Nhóm authority dùng checkpoint ngay sau authorization hoặc sau khi handler trả kết quả và trước transaction commit. Lượt mutation-first kiểm lock bằng SQL error 1222 hoặc quan sát SQL waiter, sau đó kiểm state và thứ tự commit. Các ca authority dùng thay đổi synthetic SQL cho permission/account/family. Ca managed client gọi reconciler thật và xác nhận disable tăng generation, thu hồi family và không sai audit. Các fixture quan sát hàng đợi khóa cần VIEW SERVER STATE trên SQL Server 2017.

## Regression và provenance

| Kiểm chứng | Kết quả |
| --- | --- |
| .NET tools, locked restore và solution build | PASS, 0 warning và 0 error ở lượt build chốt. Diff không đổi lock file hoặc dependency pins. Serenity core patch 0. |
| Integration SQL Server | 281 PASS, 0 FAIL, 0 skip. Một ca explicit được tách lọc khỏi lượt mặc định. 41 ca mới so với mốc 240. |
| Restore SQL explicit | 1/1 PASS khi chạy riêng |
| .NET SDK, TS SDK, web probe, contract tooling | 30/30, 23/23, 4/4 và 6/6 PASS. |
| OpenAPI export, generated SDK, SDK fixture | Byte-match cho OpenAPI 1.7.0, 30 operation gồm 20 Administration. Generated SDK và fixture check PASS. |
| Browser, Native và independent consumers | Warehouse browser/.NET, managed Web/Native PKCE + refresh, Native SQL outage 503 và hai packed Administration consumers PASS. Nâng cấp từ binary baseline pin giữ membership, grant và identity của official application. |
| Lost ACK và ingress | Native lost ACK qua Kestrel/SQL/DPAPI PASS. Ingress và quota PASS hai lượt, lượt thứ hai đổi nguồn TCP. |

Exact commands, start/end ICT, limits và raw artifacts được lưu trong manifest local. [Manifest bàn giao](manifest.json)

| Artifact đã dùng | SHA-256 |
| --- | --- |
| OpenAPI 1.7.0 | `751378bbdd02d8f25782a43241ba5bc274cf92e8122b9f06bedabca1bcf98297` |
| `sdk-packages/consumed/serenity-api-sdk-1.7.0.tgz` | `71ecbfc412d9d6c4d3209d83051be4034d5524db1c235596872384220a992760` |
| `sdk-packages/consumed/SerenityApi.Sdk.1.7.0.nupkg` | `21220e90b642ac3462ba47e1dabfdbfdebd3a97c007dda0bdae516faaea1914b` |

## Findings và giới hạn

- Audit RED ghi 5 ca thất bại vì chưa có PermissionDelta. Migration thử ban đầu dùng tham số thứ hai của ISJSON, SQL Server 2017 từ chối. Migration cuối dùng ISJSON một tham số và kiểm ký tự mở array. GREEN kiểm fresh, upgrade, bounds, atomicity và runtime permission. Lượt build chia sẻ Debug DLL bị khóa và các bước mở runner sau đó cũng được giữ riêng.
- Review độc lập phát hiện probe sau revoke cần kiểm đúng quyền vừa thu hồi, credential oracle cần so sánh trong SQL, và audit oracle cần thêm Granted/generation. Các sửa chữa lần lượt kiểm đúng Warehouse:Read trong RolePermission, chỉ đưa boolean credential vào receipt, và đối chiếu trực tiếp grant/state trên SQL. Rà soát tĩnh chưa phát hiện finding sản phẩm P0/P1 trong audit, migration và readiness.
- Binary trước tương thích với SQL INSERT cũ qua migration bổ sung. Rollback giữ cột và record đã commit. SDK 1.2 compatibility vẫn dùng bằng chứng gốc SAPI-06. Username/CSRF source mutants, topology production và downgrade hoàn chỉnh ở đích vẫn theo backlog. [Runbook](../../operations/sapi-04b-handoff.md#nâng-cấp-audit-quyền-quản-trị) · [SAPI-06](../SAPI-06/closeout.md)
- Receipt gốc #29 và #30 khớp bốn hash đã công bố. Bundle lưu các console log SAPI-05–07 và OpenAPI 07E tìm được. Chưa tìm thấy TRX gốc hoặc archive SDK gốc của các lượt SAPI-05–07 trong thư mục artifacts. Archives và TRX 07F có provenance mới.
- GitHub SQL CI `NOT_VERIFIED`. [Run trên source kiểm chứng](https://github.com/chung6a8m/serenity-api/actions/runs/47536294207) dừng ở bước kéo SQL image với `manifest unknown`, exit 125. Phạm vi nghiệm thu là local.
