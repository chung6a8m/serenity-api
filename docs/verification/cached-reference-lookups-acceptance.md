# SAPI-10 — Acceptance matrix cho Cached Reference Lookup (PLANNED)

18 ID dưới đây là **expected oracle**, KHÔNG phải test PASS hay evidence đã chạy. Sau PR code, ghi observed result/commit full SHA/CI run/SQL raw receipts tại docs/evidence/SAPI-10/closeout.md theo [evidence policy](evidence-policy.md). [ADR-006](../decisions/ADR-006-cached-reference-lookups.md) · [Contract](../contracts/cached-reference-lookup-api.md).

| ID | Case bắt buộc | Expected / Oracle | Evidence tối thiểu |
| --- | --- | --- | --- |
| ACC-CREF-001 | Golden compatibility hiện hữu | Warehouse/Lookup, AdminRoleLookup, Permission/Tree, Role/List giữ wire semantics/status/headers/scope; no breaking OpenAPI diff | Baseline 1.9.0 vs candidate HTTP golden + comparator |
| ACC-CREF-002 | Eligibility/registration | Chỉ RoleId/RoleName qua typed reference; Warehouse owner-scoped, User, Permission catalog và unknown keys không thành cached surface | Source allowlist + endpoint inventory/negative 404 |
| ACC-CREF-003 | Bounded full snapshot | 0 và 500 rows trả toàn bộ sorted RoleName/RoleId, exact properties và int32 ID; 501 rows trả 409 ReferenceCatalogTooLarge, không trả partial/cache truncated | Real SQL synthetic + HTTP property/overflow |
| ACC-CREF-004 | Revision correctness | Same projection revision ổn định qua requests/restart; rename/create/delete đổi revision; RolePermission/UserRole-only không làm đổi revision; không dùng COUNT/MAX(id) | SQL fixtures + exact snapshot/hash comparisons |
| ACC-CREF-005 | Cold/warm server cache | Cold load đọc SQL Role rows tối đa một bounded command; warm/matching-revision không đọc Role table lần nữa; concurrent cold single-flight | SQL command observer + concurrency gates |
| ACC-CREF-006 | Commit invalidation | Role Create/Update/Delete của application commit xong: request mới cùng bearer thấy Role projection và revision mới, kể cả warm path | Real SQL transaction/HTTP tests trước và sau commit |
| ACC-CREF-007 | No-op và rollback | No-op rename, Version conflict, validation lỗi hoặc rollback không công bố snapshot chưa commit; dữ liệu cũ còn đúng | SQL rollback + HTTP + cache generation observer |
| ACC-CREF-008 | Refill race | Read cold bắt đầu trước commit nhưng hoàn tất sau invalidation không được republish old snapshot; concurrent writers/readers không tạo stale post-commit | Deterministic barriers + SQL traces/generation fence |
| ACC-CREF-009 | TTL / DB failure | TTL tối đa 60s; hết TTL đọc lại SQL; khi DB unavailable hoặc fail auth authority không lấy stale quá TTL để trả 200 | Fake TimeProvider + real-SQL failure / service errors |
| ACC-CREF-010 | DML ngoài ứng dụng | Direct SQL thay Role khi host đang chạy không được hứa immediate invalidation; TTL/restart hoặc explicit maintenance theo runbook phục hồi; không có public flush | SQL direct update + time/restart observations + runbook |
| ACC-CREF-011 | Bearer/cookie boundary | Anonymous/cookie-only 401; bearer có admin scope+permission 200; cookie user B + bearer user A quyết định theo bearer A | TestServer HTTPS negative/positive receipts |
| ACC-CREF-012 | Caller A/B/A warm cache | Hai admin hợp lệ cùng Role projection nhưng không chia sẻ quyền: B bị giảm scope/permission 403 khi cache A warm, A vẫn 200; no leakage | SQL security mutation + same-token HTTP A/B/A |
| ACC-CREF-013 | Revoke, account state, /me | Revoke session/khóa user/xóa permission sau commit: request mới cùng token 401/403, /me operations đúng; cached KnownRevision không bypass | Real SQL/HTTP same-token sequential tests |
| ACC-CREF-014 | SDK auth isolation/single-flight | TS/.NET helper cache riêng từng auth context, 30s TTL, switch/logout/401/403 clear; revalidation true giữ items; không có snapshot thì retry full; concurrent SDK requests single-flight | TS/.NET helper unit tests + memory probes |
| ACC-CREF-015 | Validation/negative/no SQL | KnownRevision >128, non-ASCII/sai kiểu, unknown fields, malformed JSON, oversized payload, bad method/media => correct 400/405/413/415; denied/invalid request không query Role table | HTTP negative matrix + SQL command count |
| ACC-CREF-016 | OpenAPI, /me, generated SDK | AdminRoleReference requirements/schemas/HTTP đúng host export; TS/.NET SDK typed + packaged consumers gọi qua HTTPS; API 1.10.0 chỉ additive | Export/comparator/transition, scripts, packed consumer results |
| ACC-CREF-017 | Profiles / no dynamic surface | Profile Administration đóng trả 404; DynamicData/DynJS/unknown dynamic routes vẫn 404; no core patch/Pro/migration | EndpointDataSource inventory, upstream diff/dependency audit |
| ACC-CREF-018 | Resource/performance/restart/fallback | Cache chỉ một bounded Role snapshot per host; 501 fallback paged lookup thực sự; restart không nhận revision sai, warm hit giảm SQL role reads; failure không giả success | Rehearsal restart, SQL count/latency comparison + SDK fallback |

## Fixturing và bằng chứng

- **Role dataset:** seed 0, 1, 3, 500 và 501 records trong DB synthetic; RoleName unique theo normalized unique index UQ_Roles_RoleNameKey. Đừng tạo duplicate RoleName trái migration; tie-break bằng mô phỏng canonical sort/ID hoặc static fixtures. Đặt tên Unicode, đổi tên giữ ID, rename về tên cũ, create/delete, no-op, RolePermission/UserRole-only.
- **Authority:** ít nhất A/B admin, một user thiếu permission, một client thiếu administration.read, session revoke, role/permission changes. Cùng bearer trước/sau commit; warm snapshot A/B/A. SQL observers đếm riêng role snapshot queries và authentication/permission queries (auth có thể vẫn query trên mỗi request).
- **Transactions và races:** dùng source hooks/barriers deterministic, không dùng sleep arbitrary. Phải chứng minh stale read không được publish sau invalidation (cache generation fence), commit error không trigger invalidation và request sau commit không thấy stale.
- **SDK:** fake clock/TimeProvider; concurrent session calls; account switch; 401/403; missing cached entities with Unchanged true; 409 paged fallback; không ghi cache lên localStorage/IndexedDB/disk; không bao giờ dùng cache để xác nhận grant.
- **HTTP contract:** exact required DTO property sets, strict PascalCase, headers, status, 500/501 cap, body limits; normal Role Lookup vẫn hoạt động khi fallback. 304 không hợp lệ trên POST trong contract này.
- **Performance:** ít nhất cold vs warm vs invalidated vs fallback, ghi số SQL command Role table/elapsed/alloc nếu có. Không đặt threshold tốc độ cứng theo laptop; bắt buộc chứng minh warm không query Role table và không tăng RAM không giới hạn.
- **Evidence:** gắn source full SHA, OS/SQL/.NET/Node, lệnh chạy, CI raw run, output đã che bearer/secrets, định danh fixture synthetic; split SOURCE_REVIEWED/LOCAL_VERIFIED/CI_VERIFIED/BLOCKED. Không suy diễn PASS từ docs-only hoặc merge; không auto-merge.

## Stop conditions

Nếu Role source không thực sự caller-neutral, update path ngoài scope thay dữ liệu mà không có invalidation an toàn, cache hit bỏ qua current authority, concurrency barrier fail hoặc cần patch/mở DynamicScripts: giữ FAIL/BLOCKED, không vô hiệu hóa test hay đổi oracle để ép merge. Nếu đa host/tenant trở thành bắt buộc, làm ADR bổ sung thay vì dự đoán đã hỗ trợ.
