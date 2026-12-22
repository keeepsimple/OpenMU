# openmu

Server OpenMU (.NET).

@AGENTS.md

## Chọn model theo loại việc

- **Research, brainstorm, lên plan, review:** dùng **Opus 5.5** với effort **medium**.
  Làm trong phiên chính. Nếu cần giao cho agent thì gọi Agent với `model: "opus"`, `effort: "medium"`.
- **Implement (viết code, sửa code, chạy test theo một plan đã duyệt):** dùng **Sonnet 5.5**.
  Phiên chính (Opus) không tự viết code của plan; giao từng task cho Agent với `model: "sonnet"`,
  kèm đường dẫn plan + spec và số task, rồi tự kiểm kết quả (test, diff) trước khi sang task sau.
- Sửa nhỏ không có plan (vài dòng, cấu hình) thì làm luôn trong phiên chính, không cần giao.
