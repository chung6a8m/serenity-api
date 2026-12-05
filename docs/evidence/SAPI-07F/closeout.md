# SAPI-07F — Administration Security & Evidence Closure

Base `5794a1804355b59c0e85482589498e98f5601e1d`. Phần triển khai dùng checkout hiện tại. [Kế hoạch](../../superpowers/plans/2026-12-05-sapi-07f-administration-security-evidence.md) · [Ma trận](../../verification/managed-clients-and-administration-acceptance.md)

## Cơ chế được kiểm tra

Administration WriteGuard lấy application lock theo transaction, rồi kiểm managed client, account revision, token family và PermissionGeneration. Quyền trực tiếp và memberships của actor được load lại trong evaluator cô lập. Role permissions dùng cache theo generation. Membership, role grant và rename kiểm grant sources sau khi lấy khóa, gồm virtual `Role:<name>` và implication một cấp của Serenity.

Audit ghi delta theo key từ snapshot SQL đã khóa. Direct permissions lưu Inherit, Grant, Deny. Role permissions lưu Absent và Grant. Audit dùng cùng transaction với mutation, version và generation. Giới hạn SQL 2.700.000 byte đủ cho tối đa 2.000 delta trong một full replacement. Migration giữ audit cũ và không yêu cầu runtime principal có SELECT audit. [Runbook](../../operations/sapi-04b-handoff.md#nâng-cấp-audit-quyền-quản-trị)

Public IsActive giữ boolean của API 1.7.0. SQL/Serenity giữ representation nội bộ. [ADR](../../decisions/ADR-003-independent-api-contract.md#biểu-diễn-isactive-trong-administration)

## Kết quả kiểm chứng

Đang thu kết quả theo evidence policy.
