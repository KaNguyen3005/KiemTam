# Kiếm Tâm Desktop

Ứng dụng desktop tiếng Việt cho **Windows 10/11 x64** giúp quản lý việc cá nhân và ghi thời gian bằng đồng hồ đếm lên, hoạt động hoàn toàn ngoại tuyến bằng **C# / .NET 8, WPF + MVVM, Microsoft.Data.Sqlite**.

---

## 1. Tính năng chính (Phạm vi P0)

- **Quản lý việc hằng ngày:** Thêm nhanh (1–120 ký tự), sửa tên & ghi chú *“Lần tới làm gì?”* (tối đa 500 ký tự), ghim/bỏ ghim, tìm kiếm tiếng Việt không dấu (kể cả `đ/Đ`), lọc *Đang mở / Đã xong / Lưu trữ*, lưu trữ/khôi phục và mở lại việc đã xong.
- **Đồng hồ đếm lên & nghỉ tự do:** Bắt đầu/Làm tiếp, Bấm giờ nhanh (*“Việc chưa đặt tên”*), Dừng, Hoàn thành, Chuyển sang B trong một giao dịch nguyên tử, và chế độ *Nghỉ ngay* tĩnh (không đếm ngược, không chuông ngắt).
- **Khôi phục sau sự cố & sửa giờ:** Lưu ngay ID và mốc bắt đầu vào SQLite (`WAL` + `synchronous=FULL`). Tự tính thời gian từ mốc đã lưu khi máy ngủ/tắt điện; gợi ý kiểm tra khi phiên đạt ≥ 4 giờ; sửa/xóa phiên đã đóng với kiểm tra chống chồng lấn `[startMs, endMs)`.
- **Nhật ký & lịch đóng góp:** Tổng hôm nay (tự đổi ngày lúc 00:00 giờ Việt Nam `Asia/Ho_Chi_Minh`), biểu đồ 7 ngày gần nhất, lịch đóng góp 53 tuần (5 mức màu + chấm hoàn thành độc lập) và chi tiết theo từng đoạn phiên.
- **Tích hợp Windows:** Bộ cài tự chứa `KiemTam-Setup-x64.exe` cài theo người dùng hiện tại, lối tắt menu Start, chỉ chạy 1 bản (Single Instance), nút `X` / `Alt+F4` ẩn xuống khay hệ thống, phím tắt `Ctrl+N` (thêm việc) và `F8` (bắt đầu/dừng việc chính), menu khay chuột phải (`Mở Kiếm Tâm`, `Dừng`, `Thoát`).

---

## 2. Cấu trúc dự án

```text
KiemTam/
├── KiemTam.sln
├── Kiem-Tam-SRS.md
├── src/
│   ├── KiemTam.Core/       # Thời gian VN, mô hình, SQLite, migration, SessionCoordinator, Statistics, Backup
│   └── KiemTam.App/        # WPF MVVM, giao diện Kiếm Tâm, khay hệ thống, phím tắt, SingleInstance, font & icon offline
├── tests/
│   ├── KiemTam.Tests/      # Unit test TC-01..TC-18, TC-21..TC-24, TC-30 + Benchmark hiệu năng Release x64
│   └── KiemTam.App.Tests/  # Test giao diện & tích hợp Windows (TC-19, TC-20, TC-26..TC-29)
├── installer/
│   ├── KiemTam.iss         # Kịch bản Inno Setup 6 (PrivilegesRequired=lowest, bảo toàn dữ liệu cá nhân)
│   └── build-installer.ps1 # Script tự động publish Release x64 self-contained + đóng gói EXE
├── dist/
│   └── KiemTam-Setup-x64.exe
└── docs/
    └── screenshots/        # Ảnh chụp cửa sổ 1280×800, 800×560, Nhật ký & menu khay
```

---

## 3. Cách build, chạy và kiểm thử

### Yêu cầu
- Windows 10/11 x64
- .NET 8 SDK (`8.0.x`)
- Inno Setup 6 (chỉ cần khi đóng gói `KiemTam-Setup-x64.exe`)

### Chạy từ mã nguồn
```powershell
dotnet restore KiemTam.sln
dotnet run --project src\KiemTam.App\KiemTam.App.csproj
```

### Chạy toàn bộ kiểm thử (Debug)
```powershell
dotnet test KiemTam.sln --filter "Category!=Benchmark"
```

### Chạy benchmark hiệu năng (Release x64 — 1.000 việc & 10.000 phiên)
```powershell
dotnet test tests\KiemTam.Tests\KiemTam.Tests.csproj -c Release --filter "Category=Benchmark" --logger "console;verbosity=detailed"
```

### Build bộ cài EXE tự chứa
```powershell
powershell -ExecutionPolicy Bypass -File installer\build-installer.ps1 -Version "1.0.1"
```
Bộ cài sẽ được xuất tại `dist\KiemTam-Setup-x64.exe`.

### Phát hành bản cập nhật mới lên GitHub Releases (1 lệnh)
```powershell
powershell -ExecutionPolicy Bypass -File installer\publish-release.ps1 -Version "1.0.2" -Notes "Mô tả thay đổi"
```
Máy đã cài Kiếm Tâm sẽ tự kiểm tra bản mới khi có mạng (hoặc bấm **Cài đặt → Kiểm tra cập nhật**), xác thực mã SHA-256 và tự cài đè im lặng mà vẫn giữ nguyên `kiem-tam.db`. Link tải bản mới nhất cố định:
`https://github.com/KaNguyen3005/KiemTam/releases/latest/download/KiemTam-Setup-x64.exe`

---

## 4. Vị trí dữ liệu cá nhân, sao lưu và khôi phục

- **Tệp cơ sở dữ liệu SQLite:** `%LOCALAPPDATA%\KiemTam\kiem-tam.db` (mỗi tài khoản Windows một kho riêng).
- **Bản sao tự động trước nâng cấp lược đồ:** `%LOCALAPPDATA%\KiemTam\backups\`.
- **Nâng cấp / gỡ / cài lại:** Bộ cài **không xóa** thư mục `%LOCALAPPDATA%\KiemTam`, nên dữ liệu việc và lịch sử thời gian luôn được giữ nguyên.
- **Xuất bản sao thủ công:** Mở **Cài đặt → Xuất bản sao (JSON)** (cần dừng phiên đang chạy trước). Tệp JSON UTF-8 `schemaVersion: 1` chứa đầy đủ việc (kể cả việc đã cất), các phiên đã đóng và cài đặt.
- **Khôi phục bản sao:** Mở **Cài đặt → Khôi phục từ bản sao**. Hệ thống kiểm tra toàn bộ cấu trúc, độ dài, ID trùng, liên kết việc, mốc thời gian hợp lệ và chống chồng lấn phiên trước khi hiện màn hình xem trước. Bạn có thể bấm *Lưu bản hiện tại trước* rồi mới xác nhận thay thế.
