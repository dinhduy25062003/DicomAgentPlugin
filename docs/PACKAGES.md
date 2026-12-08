# Gói cài đặt Windows và Ubuntu/Debian

Phiên bản hiện tại: **0.0.5**, CPU **x64/amd64**. Host và Desktop đều self-contained .NET 8.

Bản 0.0.5 đặt tên file gửi SaaS theo mẫu `TênFileBase_GuidID.dcm`, sử dụng ID ảnh đã lưu để tên ổn định. Desktop truyền tên file gốc khi chọn/import; storage tiếp tục dùng tên UID. Ca cũ hoặc ảnh C-STORE không có tên gốc dùng tên UID làm base.

Bản 0.0.4 gộp hai nút chọn file/chọn thư mục thành một nút **Chọn file**, đồng bộ hướng dẫn trên màn hình. Hộp thoại cho chọn nhiều file DICOM cùng lúc bằng Ctrl/Shift; các file tiếp tục được import lần lượt vào ca đang xem.

Bản 0.0.2 thêm nén JPEG 2000 Lossless trước upload, xác minh từng frame và chỉ dùng bản nén nhỏ hơn; bản gốc luôn giữ nguyên. Windows Setup kèm Visual C++ v14 x64 runtime để codec chạy trên máy mới. [Chi tiết và các trường hợp gửi nguyên bản](LOCALHOST-WEB-SAAS.md#nén-dicom-trước-upload).

Bản 0.0.1 đổi bộ trạng thái request thành bốn giá trị dùng chung cho Desktop, bộ lọc danh sách và API local: `new` (Mới), `uploading` (Đang gửi ảnh), `done` (Hoàn tất), `error` (Lỗi). Trạng thái `review` cũ được đọc thành `error` khi nạp, không ghi lại file JSON cho tới lần lưu kế tiếp; luồng xác nhận trước khi gửi lại giữ nguyên.

Bản 0.2.15 Việt hóa nhãn trạng thái ca, trạng thái dịch vụ, bộ lọc và thông báo kết quả gửi ảnh/kết nối trên Desktop. Mã trạng thái API và dữ liệu lưu giữ nguyên. Test giao diện được cập nhật để kiểm tra nhãn tiếng Việt, màu trạng thái và mã gốc.

Bản 0.2.13: trong tab **Thực hiện dịch vụ**, nút **Dừng nhận cho ca** chỉ bật khi ca đang xem là ca đang **Thực hiện / Nhận ảnh**; nút bị khóa khi đang xử lý thao tác. Chuyển xem ca khác không cho phép dừng nhầm ca đang nhận.

Bản 0.2.8 thêm Lưu và áp dụng tự động: app xác thực quản trị bằng polkit/UAC, cấp quyền thư mục ảnh đã chọn và tự restart service. Linux hỗ trợ cả thư mục con trong home, chỉ bind đúng thư mục được chọn; lỗi áp dụng khôi phục cấu hình trước đó. Đợi upload SaaS xong mới lưu. Không cần lệnh cấp quyền/restart sau khi bấm Lưu. Bản 0.2.7 thêm theme sáng/tối tông xanh dương cho cả ba màn hình và hộp xác nhận. Chọn tại **Cấu hình kết nối → Giao diện Desktop → Chủ đề màu**; áp dụng ngay, ghi nhớ theo tài khoản, không cần restart dịch vụ. Chữ nút chính luôn trắng khi hover/nhấn trên nền xanh đậm. Bản 0.2.5 làm mới giao diện Desktop: light theme xanh dương, sidebar trái thay tab ngang, header riêng với badge trạng thái, empty state thân thiện; logic và API giữ nguyên. Bản 0.2.5 tổ chức lại code cho dễ đọc, dễ debug. Bản 0.2.3 chặn tạo trùng bộ resModel + resId + PartnerId khi ca cũ còn new, vẫn cho tạo khi ca cũ đã done. Bản 0.2.2 bổ sung quyền dùng UI ngay sau cài và tùy chọn UI autostart trên cả hai OS; giữ Controller → Application → Infrastructure, API localhost, request JSON theo tenant đầu tiên, chọn/nhận DICOM và Done upload SaaS. [Hướng dẫn luồng mới](LOCALHOST-WEB-SAAS.md). Cài đè giữ ảnh, history, settings và request/tenant binding.

## Windows Setup.exe

Bản Windows **0.1.1** bổ sung SCU tự cài vào `%SystemDrive%\DicomSimulator` (thường `C:\DicomSimulator`), Desktop không mở console và bấm X ẩn xuống system tray. Menu tray có Open và Exit desktop; Exit không dừng service. Vị trí trong nhóm hidden icons do Windows quyết định. Tạo ảnh thử vào TEMP, không ghi vào thư mục binaries của simulator.

Artifact mới: `publish/installers/DicomAgent-0.0.5-win-x64-Setup.exe`.

1. Copy duy nhất file Setup.exe sang máy Windows x64, thoát Desktop Agent đang mở qua menu tray → **Exit desktop** nếu có (bấm X chỉ ẩn).
2. Chạy Setup.exe, chấp nhận elevation để cài service và ACL.
3. Nhập Windows account của người vận hành, dạng `COMPUTER\user` hoặc `DOMAIN\user`. Không nhập mật khẩu. Tài khoản này được thêm vào `DicomAgentOperators`.
4. Setup cài Host/Desktop vào `%ProgramFiles%\DicomAgent`, cài và tự khởi động Windows Service `DicomAgent` bằng identity `NT SERVICE\DicomAgent`.
5. Mở **DICOM Desktop Agent** từ Start Menu ngay sau khi cài; quyền theo SID được cấp trực tiếp nên không cần đăng xuất.
6. Cấu hình AE/IP/port/storage/allowlists trong UI rồi bấm Lưu cấu hình. Chấp nhận UAC nếu được yêu cầu; app tự áp dụng và restart service. Firewall chưa tự mở; quản trị mở rule LAN chỉ từ IP máy X-quang được phép.

Không cần cài .NET Runtime trên máy khách. Không tách riêng một Desktop.exe khỏi DLL/native files trong thư mục publish; Setup.exe đã chứa tất cả các file này.

Gỡ bằng Settings → Apps → DICOM Desktop Agent hoặc `%ProgramFiles%\DicomAgent\Uninstall.exe`. Uninstaller gỡ service/firewall/shortcut/đăng ký ứng dụng; **giữ lại ảnh, SQLite, cấu hình, tài khoản/group thư mục binaries và thư mục simulator** để tránh xóa storage tùy chỉnh mà khách hàng đặt dưới thư mục cài đặt. Có thể xóa binaries thủ công sau khi xác nhận không có dữ liệu cần giữ.

Gói chưa ký Authenticode. Chưa kiểm thử chạy/cài/gỡ thực tế trên Windows; chỉ cross-build NSIS và kiểm tra payload từ Linux. Cần xác nhận trên Windows VM trước triển khai tại phòng khám.

## Ubuntu/Debian `.deb`

Artifact: `publish/installers/dicom-agent_0.0.5_amd64.deb`.

Tại thư mục chứa file tải về:

```bash
sudo apt install ./dicom-agent_0.0.5_amd64.deb
```

Gói tự nhận tài khoản gọi sudo, cấp ACL cho phiên hiện tại và bật service ngay. Không cần usermod hoặc đăng xuất. Sau đó mở **DICOM Desktop Agent** trong menu ứng dụng hoặc chạy:

```bash
dicom-agent-desktop
systemctl status dicom-agent.service
```

Gói tự cài binaries vào `/opt/dicom-agent`, systemd unit, Desktop launcher/icon và tài khoản hạn chế `dicom-agent`; tạo `/var/lib/dicom-agent` với group operator và quyền hạn chế. Tài khoản gọi `sudo apt install` được nhận qua SUDO_USER/SUDO_UID để cấp quyền ngay; PKEXEC_UID cũng được hỗ trợ. Với cài đặt root không có người dùng gốc, quản trị có thể chỉ định DICOM_AGENT_OPERATOR_USER. Không tự mở firewall. Data mặc định `/var/lib/dicom-agent/storage`, DB/config nằm trong `/var/lib/dicom-agent`.

Dependencies native X11/font/ICU/OpenSSL được khai báo để `apt` giải quyết. Không cần .NET Runtime. Cần Internet hoặc nguồn apt/cache offline có đủ dependencies nếu máy chưa cài chúng. Sau cài đặt, nhận/lưu DICOM không cần Internet. UI cần phiên đồ họa; Host không cần mở UI. Gói dành cho Ubuntu/Debian amd64 dùng systemd, libc >=2.34; các distro/phiên bản khác cần kiểm thử native dependencies riêng.

Gỡ:

```bash
sudo apt remove dicom-agent
# Hoặc purge metadata package, vẫn giữ ảnh/DB/settings/tài khoản/group:
sudo apt purge dicom-agent
```

Package không chứa file DICOM, DB hay settings khách hàng. remove/purge không tự xóa `/var/lib/dicom-agent` hoặc custom storage. Không cài song song bằng script install.sh và gói deb (unit cài thủ công trong `/etc/systemd/system` có thể ghi đè unit do package quản lý).

## Một lệnh tạo cả hai bộ cài trên Linux

Chạy từ thư mục source:

```bash
bash deploy/release.sh
```

Lệnh tự tăng patch (ví dụ 0.2.8 → 0.2.9), đồng bộ version trong project/script/tài liệu, restore → build → test, publish mới cả Windows/Linux, tạo `.deb` và `Setup.exe`, trích xuất đối chiếu payload rồi cập nhật `publish/installers/SHA256SUMS`. Không tự cài lên máy, restart service, commit hoặc push. Giữ các bộ cài cũ. Nếu bước nào lỗi, script dừng; sửa lỗi rồi chạy lại (lần sau tăng patch tiếp).

Có thể chỉ định version mới:

```bash
bash deploy/release.sh 0.3.0
```

Version phải lớn hơn version hiện tại, không dùng lại bản đã phát hành để tránh apt giữ bản cũ. Kết quả nằm trong `publish/installers/`.

Script tự tìm SDK tương thích global.json từ PATH, DOTNET_ROOT, ~/.dotnet và các vị trí hệ thống. SDK được chọn dùng xuyên suốt các bước Bash/PowerShell con, nên chạy từ PowerShell cũng không bị chọn nhầm SDK hệ thống cũ. Không có SDK phù hợp thì dừng trước khi đổi version.

Máy build cần .NET SDK theo global.json, PowerShell (`pwsh`), NSIS (`makensis`), Python 3 (>=3.11), dpkg-deb, 7z và flock. Script tìm NSIS trong PATH, hoặc biến MAKENSIS/NSISDIR, hoặc cache `${XDG_CACHE_HOME:-~/.cache}/dicom-agent-build/nsis/` (bố cục package Debian `usr/bin/makensis` + `usr/share/nsis`). Không dùng NSIS tạm trong /tmp. Windows đích không cần những công cụ build này.

## Build lại

Trên Linux:

```bash
bash deploy/linux/publish.sh
bash deploy/linux/build-deb.sh 0.0.5
# Để build Windows installer, cần PowerShell và NSIS trên máy build:
pwsh -NoProfile -File deploy/windows/publish.ps1
# Cài makensis qua package nsis trên máy build nếu chưa có, hoặc đặt MAKENSIS/NSISDIR cho tool unpack cục bộ:
bash deploy/windows/build-installer.sh 0.0.5
```

Trên Windows, cài NSIS cho máy build rồi:

```powershell
./deploy/windows/build-installer.ps1 -Version 0.0.5
# Nếu binaries đã publish:
./deploy/windows/build-installer.ps1 -Version 0.0.5 -SkipPublish
```

NSIS chỉ cần trên máy build, không cần trên máy khách. Công cụ Debian `dpkg-deb` cũng chỉ cần cho build hoặc cài gói deb. SHA-256 của hai artifact nằm trong `publish/installers/SHA256SUMS`.

## Kiểm chứng nền tảng gói 0.1.x

- Build `.deb`, kiểm tra metadata và checksum toàn bộ payload sau extract.
- Parse shell/PowerShell maintainer/setup scripts và validate `.desktop`; `apt-get -s install` giải quyết dependencies thành công trên Ubuntu 26.04 hiện tại (chỉ mô phỏng).
- Chạy Receiver từ binary trích xuất `.deb`: SCU tổng hợp C-ECHO/C-STORE/duplicate, SQLite/file/hash/IPC và SIGTERM.
- Compile Setup.exe bằng NSIS, 7-Zip kiểm tra archive thành công; đối chiếu SHA-256 toàn bộ 218 file Host/Desktop trích xuất với binaries publish.
- Chưa chạy maintainer scripts dưới root, cài/gỡ qua apt/systemd trên VM, hoặc cài/gỡ Windows thực tế. Không thay đổi service/firewall của máy development.

Luồng và kiểm chứng ứng dụng 0.2.2: [LOCALHOST-WEB-SAAS.md](LOCALHOST-WEB-SAAS.md), [VERIFICATION.md](VERIFICATION.md).


Từ 0.2.2, **Cấu hình kết nối → Mở giao diện khi đăng nhập máy → Lưu tùy chọn khởi động** bật/tắt autostart UI cho tài khoản hiện tại trên cả Windows và Linux. Dịch vụ Host vẫn tự chạy khi cài và khi boot, độc lập với UI. Linux cấp ACL readonly theo UID trên data/file kết nối HTTP; Windows cấp SID trực tiếp trên data để phiên hiện tại không cần làm mới group token.

Theme mặc định là Sáng. Lựa chọn giao diện lưu riêng tại `%LOCALAPPDATA%\DicomAgent\appearance.json` trên Windows hoặc `${XDG_CONFIG_HOME:-~/.config}/DicomAgent/appearance.json` trên Linux; không nằm trong settings của Host. Cài đè không xóa lựa chọn này.

Từ 0.2.8, nút **Lưu cấu hình** dùng helper trong Host đã cài để cấp quyền thư mục và áp dụng cấu hình. Linux có dependency `pkexec` và policy polkit; cần phiên Desktop có authentication agent. Windows dùng UAC. Hộp xác thực là của hệ điều hành; không mở terminal, không nhập lệnh. Đợi gửi SaaS xong trước khi lưu. Sau khi service tự khởi động lại, bật nhận lại cho ca đang thực hiện.
