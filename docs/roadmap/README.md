# Roadmap triển khai

Ngày baseline **04/12/2026**. [SAPI-00 đã đóng](../evidence/SAPI-00/closeout.md), [SAPI-01 đã đóng](../evidence/SAPI-01/closeout.md), [SAPI-02 đã đóng](../evidence/SAPI-02/closeout.md) và [SAPI-03 đã đóng](../evidence/SAPI-03/closeout.md) trong phạm vi Development proof.

Tài liệu này là mục lục và thứ tự thực hiện; [increment cards](increments.md) là nguồn chi tiết về phạm vi, đầu ra và điều kiện hoàn thành. Các yêu cầu kỹ thuật nằm trong [architecture](../architecture/overview.md), [authentication lifecycle](../security/authentication-lifecycle.md) và [API contract](../contracts/api-contract.md).

## Kết quả chương trình

Một API .NET 10 tái sử dụng Serenity, xác thực bằng JWT/refresh token qua OpenIddict, sử dụng được từ ít nhất hai client không phụ thuộc runtime frontend Serenity. Mục tiêu 0 patch core phải được chứng minh. Warehouse là vertical slice dùng để kiểm chứng các ranh giới này.

## Các increment

| Increment | Mục tiêu độc lập | Phụ thuộc | Trạng thái ứng dụng |
| --- | --- | --- | --- |
| SAPI-00A | Host, nguồn và toolchain có thể tái lập | Bộ tài liệu nền | [CLOSED](../evidence/SAPI-00A/closeout.md) |
| SAPI-00B | Chứng minh login → bearer → principal → permission → Warehouse/List | 00A | [CLOSED](../evidence/SAPI-00B/closeout.md) |
| SAPI-00C | Chứng minh JSON contract và client không dùng corelib | 00B | [CLOSED](../evidence/SAPI-00C/closeout.md) |
| SAPI-01A | Membership, password hashing và account policies thống nhất | 00C | [CLOSED](../evidence/SAPI-01A/closeout.md) |
| SAPI-01B | Refresh rotation, expiry và persistence có semantics rõ | 01A | [CLOSED](../evidence/SAPI-01B/closeout.md) |
| SAPI-01C | Thu hồi và account-state enforcement có bằng chứng | 01B | [CLOSED](../evidence/SAPI-01C/closeout.md) |
| SAPI-02A | HTTP/authentication/CSRF boundary nhất quán | 01C | [CLOSED](../evidence/SAPI-02A/closeout.md) |
| SAPI-02B | OpenAPI và SDK phản ánh contract thực tế | 02A | [CLOSED](../evidence/SAPI-02B/closeout.md) |
| SAPI-02C | Lookup, giới hạn truy vấn và phạm vi endpoints phụ được kiểm soát | 02B | [CLOSED](../evidence/SAPI-02C/closeout.md) |
| SAPI-03A | Warehouse CRUD hoàn chỉnh qua Serenity handlers | 02C | [CLOSED](../evidence/SAPI-03/closeout.md) · [local proof](../evidence/SAPI-03A/closeout.md) |
| SAPI-03B | Web và .NET client dùng cùng API xuyên suốt | 03A | [CLOSED](../evidence/SAPI-03/closeout.md) · [local proof](../evidence/SAPI-03B/closeout.md) |
| SAPI-04A | Restart, khóa, migration và lỗi hạ tầng có recovery | 03B | [VERIFIED · LOCAL_VERIFIED](../evidence/SAPI-04A/closeout.md) |
| SAPI-04B | Kiểm chứng nâng cấp và bàn giao baseline | 04A | [VERIFIED · LOCAL_VERIFIED](../evidence/SAPI-04B/closeout.md) |

SAPI-00 đóng với 11 acceptance IDs đã có PASS theo ma trận (giữ provenance gốc), Main CI của các PR #1–#3 lần lượt đạt 8/8, 22/22, 42/42. Browser proofs là LOCAL_VERIFIED; các ca lifecycle, SDK, Warehouse write và production còn theo roadmap. Xem [hồ sơ milestone](../evidence/SAPI-00/closeout.md).

SAPI-01 đóng với 27 ID chức năng PASS theo ma trận, bốn dòng mutation thuộc riêng 01A–01C đã ghi PASS và nhánh cache quyền của ACC-MUTATION-004 có bằng chứng local (nhánh mutant username chưa kiểm chứng). PR #4–#6 đã merge; Main CI lần lượt đạt 60/60, 84/84, 110/110. Giữ nguyên provenance của browser/process/mutation proofs và các giới hạn chưa kiểm chứng. Xem [hồ sơ milestone SAPI-01](../evidence/SAPI-01/closeout.md).

SAPI-02 đóng với PR #7–#9 đã merge, Main CI trên ba commit tích hợp đạt lần lượt 125/125, 140/140, 170/170 SQL/TestServer tests. Kết quả cuối còn .NET SDK 17/17, TypeScript SDK 19/19 và contract tooling 6/6. Theo [closeout SAPI-02](../evidence/SAPI-02/closeout.md), 14 acceptance ID PASS (LOCAL_VERIFIED), ACC-FILES-002 NOT_APPLICABLE do file capability đóng; ACC-MUTATION-005 được hoàn tất ở [SAPI-04B](../evidence/SAPI-04B/closeout.md#acc-mutation-005--oracle-phạm-vi-bản-ghi), và các acceptance Warehouse writes thuộc SAPI-03A. Không suy diễn local browser proof thành CI hay production proof.

SAPI-03 đã đóng sau PR #10–#11 và Main CI tại `fe553ec1f3c416c10de802c73fc2b46aac81fca3`: SQL/TestServer **186/186**, .NET SDK/native **19/19**, TypeScript **20/20**, web **3/3** và tooling **6/6** PASS, không fail/skip. Chín acceptance ID chức năng ở 03A/03B có proof `LOCAL_VERIFIED`, không suy diễn thành browser E2E trên CI. `ACC-MUTATION-005` đã có bằng chứng mutation phạm vi bản ghi ở [SAPI-04B](../evidence/SAPI-04B/closeout.md#acc-mutation-005--oracle-phạm-vi-bản-ghi). Xem [hồ sơ milestone SAPI-03](../evidence/SAPI-03/closeout.md).

## Trình tự và cách chia PR

1. **SAPI-00A–00C:** chứng minh các ranh giới khó trước khi mở rộng nghiệp vụ.
2. **SAPI-01A–01C:** hoàn thiện identity/token/session. Prototype trước đó chưa đủ để kết luận security acceptance.
3. **SAPI-02A–02C:** đóng contract và phạm vi API để client có thể phát triển độc lập.
4. **SAPI-03A–03B:** hoàn thiện nghiệp vụ mẫu và hai client sử dụng thật.
5. **SAPI-04A–04B:** bằng chứng recovery, nâng cấp và bàn giao.

Mỗi increment ưu tiên một PR từ nhánh mặc định mới nhất. Khi một increment cần chia tiếp, giữ mã cha, thêm hậu tố và chỉ tách nếu có đầu ra kiểm chứng độc lập. Có thể nghiên cứu/soạn test song song, nhưng không tuyên bố increment sau hoàn tất khi dependency chức năng của nó chưa có bằng chứng.

## Trạng thái và việc cập nhật

- `NOT_STARTED`: chưa triển khai.
- `IN_PROGRESS`: đã bắt đầu trên một nhánh/PR cụ thể.
- `IMPLEMENTED_CANDIDATE`: source đã có nhưng thiếu một hoặc nhiều bằng chứng bắt buộc.
- `VERIFIED`: các điều kiện của increment đã được chứng minh trên HEAD được ghi nhận; ghi rõ LOCAL_VERIFIED/CI_VERIFIED.
- `MERGED`: source/evidence tương ứng đã được merge hoặc commit theo chỉ thị; không đồng nghĩa kiểm chứng sau merge đã chạy.
- `CLOSED`: closeout liên kết commit đã tích hợp và các kiểm chứng cần thiết cho trạng thái đó.
- `BLOCKED`: còn trở ngại cụ thể, có reproduction/thiếu capability được ghi rõ.

Không đổi `NOT_VERIFIED` thành PASS bằng việc thêm một dòng vào tài liệu. Sử dụng [acceptance matrix](../verification/acceptance-matrix.md), [evidence policy](../verification/evidence-policy.md) và [closeout template](../templates/increment-closeout.md).

## Công việc tiếp theo có thể giao ngay

**SAPI-04B** đã diễn tập nâng cấp và rollback OpenIddict với dữ liệu SQL có sẵn. Baseline bàn giao tiếp tục dùng các pin ổn định. Theo dõi kiểm chứng sau tích hợp và các hạng mục mở trong [runbook bàn giao](../operations/sapi-04b-handoff.md).

## Ngoài baseline hiện tại

Nghiệp vụ bán hàng/kho vận đầy đủ, mô hình multi-tenant sản phẩm, SSO với nhà cung cấp ngoài, BFF cho sản phẩm, server nhiều node, ứng dụng mobile sản phẩm và production deployment được bổ sung khi có yêu cầu thực tế. Các kiến trúc này không được giả định là đã triển khai hoặc là điều kiện xin phép lại cho local/CI proof hiện tại.
