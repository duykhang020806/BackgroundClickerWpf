# Background Clicker

Ứng dụng WPF cho Windows: click chuột nền, ghi và phát lại macro, quản lý hồ sơ macro và 11 ngôn ngữ giao diện.

## Tải và chạy

Tải `BackgroundClickerWpf-v1.0.0-win.zip` từ [GitHub Releases](https://github.com/duykhang020806/BackgroundClickerWpf/releases), giải nén và chạy `BackgroundClickerWpf.exe`. Giữ tệp `.exe.config` cùng thư mục với EXE.

Yêu cầu Windows có **.NET Framework 4.7.2 hoặc 4.8**. Không cần cài .NET SDK để sử dụng ứng dụng.

Ứng dụng có ba chế độ: click một điểm ở cửa sổ nền, ghi macro nền và ghi macro bàn phím/chuột có tiêu điểm. Chọn chế độ, cấu hình cửa sổ/tọa độ hoặc ghi thao tác rồi dùng các nút trên giao diện để chạy/dừng. Cài đặt và hồ sơ được lưu tại `%APPDATA%\BackgroundClickerWpf`.

## Biên dịch từ mã nguồn

Cần Windows và .NET SDK 8.0 trở lên, hoặc Visual Studio có bộ công cụ WPF/.NET Framework. SDK tự khôi phục reference assemblies của .NET Framework 4.7.2 qua NuGet.

```powershell
dotnet build .\BackgroundClickerWpf\BackgroundClickerWpf.csproj -c Release
```

Tạo gói phát hành, ZIP và SHA-256:

```powershell
.\build.ps1
```

Kết quả nằm trong `artifacts\v1.0.0`. Có thể chỉ định đường dẫn SDK bằng tham số `-DotNetPath`.

## Cấu trúc

- `BackgroundClickerWpf/`: mã nguồn gốc do chủ dự án cung cấp.
- `BackgroundClickerWpf/Lang/`: 11 tệp ngôn ngữ.
- `BackgroundClickerWpf/Themes/`: giao diện WPF.
- `build.ps1`: biên dịch Release và đóng gói.

Bản phát hành v1.0.0 được biên dịch từ mã nguồn gốc. Đã kiểm tra biên dịch, khởi tạo tài nguyên WPF, cửa sổ chính và nạp đủ 11 ngôn ngữ. Chưa kiểm thử đầy đủ các luồng ghi/phát macro trên ứng dụng đích.

Quá trình biên dịch lại toàn bộ có cảnh báo CS0649 ở các trường cấu trúc Win32 được điền qua marshaling.

Copyright © TheHolyOneZ 2026. Chủ dự án chưa chỉ định giấy phép phân phối.
