# CI recovery — SAPI-05–07F / PR #32

## Phạm vi

SQL gate trước đó bị chặn bởi registry trả `manifest unknown`. PR #32 chuyển **riêng synthetic CI** từ SQL Server 2022 CU28 sang CU27-GDR1, pin registry digest, kiểm platform/digest trước build và dùng `--pull=never`. Không đổi source ứng dụng, test, retry, assertions, skip policy, acceptance contract hay production baseline. Xem [PR #32](https://github.com/chung6a8m/serenity-api/pull/32), [workflow tại source tích hợp](https://github.com/chung6a8m/serenity-api/blob/74ac9e6747d8e6ecdd21e4c25d2800b5417eacf0/.github/workflows/bootstrap.yml), [bootstrap](../../operations/bootstrap.md).

## PR regression — CI_VERIFIED

| Metadata | Giá trị |
| --- | --- |
| PR head | `71b20ceb870f1094caae3dec426258192134c2f3` |
| Checkout (PR merge ref) | `79d416bbb23b33e32f32f2004863cd7cf2c2def9` |
| Git tree (cả hai SHA) | `1925ee4275ab8e1b019a320397ce52f7d70f716b` |
| Run / attempt / job | [47544657009](https://github.com/chung6a8m/serenity-api/actions/runs/47544657009) / 1 / 145750457908 |
| Thời gian | 05/12/2026 23:53:51 ICT – 23:59:34 ICT (run metadata) |
| Toolchain | Ubuntu 24.04, .NET SDK 10.0.404, Node 26.13.1 |
| SQL image | `mcr.microsoft.com/mssql/server:2022-CU27-GDR1-ubuntu-22.04` |
| Registry digest | `sha256:cf8f0ab2ebe61feec2eed2629061a07d247f791c2a8ddda74a4ac9f06a291718` |
| Image ID | `sha256:7fb2139341715e8a71843cfc2f02bab6e95f1c52c0fa9f9a6b2e7b761f060780` |
| Platform / SQL actual | linux/amd64 / 16.0.4305.5 Developer Edition (64-bit) |

Workflow chạy locked restore/build, publish host, OpenAPI byte comparison, generated SDK/fixture check, contract compatibility, SDK tests/pack, web/.NET probes và `dotnet test --project tests/SerenityApi.IntegrationTests/SerenityApi.IntegrationTests.csproj --no-restore --no-build` với SQL Server thật. Lệnh test kết nối DB synthetic; credential tạo riêng và mask.

| Gate | Kết quả |
| --- | --- |
| Image pull / inspect / SQL startup | PASS |
| Locked restore/build, publish, OpenAPI/SDK checks | PASS |
| Contract tooling | 6/6 PASS |
| TypeScript SDK | 23/23 PASS |
| .NET SDK | 30/30 PASS |
| Web probe | 4/4 PASS |
| .NET probe | Restore/build PASS |
| SQL/TestServer | 282 total; 281 PASS, 0 FAIL, 1 explicit skip |
| Host/SDK packages | PASS |

Skip duy nhất: `SerenityApi.IntegrationTests.RefreshLifecycleTests.RestoredSnapshotRequiresOfflineInvalidationBeforeReopeningTraffic` (explicit filtering). Không tính skip vào PASS. Workflow CI xuất console summary, không xuất TRX từng test; không dùng số tổng để tuyên bố đã đối chiếu từng testcase hoặc raw authority receipts.

### Artifact integrity

Đã tải hai ZIP, đối chiếu SHA-256 với GitHub artifact metadata, CRC OK, kiểm nội dung.

| Artifact | SHA-256 (ZIP) |
| --- | --- |
| [sapi-bootstrap / 15943067648](https://github.com/chung6a8m/serenity-api/actions/runs/47544657009/artifacts/15943067648) | `409b85f2f898b95d7a6a288d687cd94e57a84f94e8690127aa051ea22f41e9d1` |
| [sapi-host / 15942967737](https://github.com/chung6a8m/serenity-api/actions/runs/47544657009/artifacts/15942967737) | `0a2ee6448f4c7811791e00c12be12bff72b488a27673ea01a716bd03724733c3` |

Retention: tới 19/12/2026 16:59 UTC theo metadata. Raw `sql-image-pull.txt`, `sql-image.txt`, `sql.txt`, `tests.txt` được đọc trực tiếp; digest/version/count khớp job logs. Hai bản `package-manifest.json` khớp byte; source là PR merge ref, workingTreeClean true, 140/140 file publish khớp hash, không thiếu/thừa file. Hash OpenAPI: `751378bbdd02d8f25782a43241ba5bc274cf92e8122b9f06bedabca1bcf98297`. Hai SDK pack 1.7.0 có trong bootstrap ZIP: .NET `25ca43694463652b5a5e809b0db386173d9e1da4392629b5fb9461eb4d708925`, TypeScript `71ecbfc412d9d6c4d3209d83051be4034d5524db1c235596872384220a992760`. [Review receipt trên PR](https://github.com/chung6a8m/serenity-api/pull/32#issuecomment-7441809055).

## Main integration — chưa xác nhận hoàn tất

PR #32 đã merge với expected head SHA vào `74ac9e6747d8e6ecdd21e4c25d2800b5417eacf0`, Git tree `1925ee4275ab8e1b019a320397ce52f7d70f716b` khớp PR tree đã chạy. [Main CI run 47545388352](https://github.com/chung6a8m/serenity-api/actions/runs/47545388352), attempt 1, job 145752734035, đang chạy SQL suite sau khi các bước image, build, publish, OpenAPI, SDK và probes đã PASS tại thời điểm ghi receipt. **Chưa ghi Main CI PASS**; cần đọc kết quả cuối và raw artifact đúng run/SHA trước khi chốt.

## Ranh giới evidence

- Regression CI trên PR đã đạt `CI_VERIFIED`; chưa xác nhận protected CI.
- 46 ID và các oracle bổ sung SAPI-07F giữ evidence local từng SHA/môi trường; không nâng đồng loạt thành CI_VERIFIED. Browser/Kestrel process, DPAPI, lost ACK native, restore explicit, key rollover, binary upgrade/rollback và mutation giữ mức đã ghi trong closeout tương ứng; production/topology và mutants chưa kiểm giữ NOT_VERIFIED.
- Việc cập nhật tài liệu Markdown độc lập không đổi hành vi; provenance runtime gắn với SHA đã thực chạy, không gắn nhầm cho commit tài liệu.
- CU27-GDR1 là lựa chọn tạm thời CI synthetic; cần kiểm lại CU28 hoặc pin mới được hỗ trợ khi registry phục hồi.
