# Kiếm Tâm Desktop

**Đặc tả yêu cầu phần mềm (SRS) · Phiên bản 1.1 · 20/12/2026**

Ứng dụng desktop cho Windows để quản lý việc cá nhân và ghi thời gian bằng đồng hồ đếm lên.

> Tôi muốn chọn một việc, bấm giờ và làm đến khi thấy mình đã xong. Lúc quay lại, tôi muốn biết mình đã đi đến đâu và nên làm gì tiếp.

Dùng tài liệu này làm đầu vào cho AI coding. Mục 10 quy định hành vi trên Windows. Mục 13 có prompt và các mốc triển khai. Bản 1.1 thay thế phương án chạy trên trình duyệt của bản 1.0.

## 01. Mục tiêu và phạm vi

**Người dùng chính** thường tự học, làm dự án và chuyển qua lại giữa đọc tài liệu, viết code và chuẩn bị báo cáo. Nghỉ đúng năm phút đôi khi gây chán. Chuông hết phiên cũng có thể cắt ngang lúc đang hiểu bài. Vì vậy, người dùng tự quyết định khi nào bắt đầu, dừng và kết thúc một việc.

### Ba câu hỏi app phải trả lời

| Lúc dùng | Câu hỏi của tôi | Cách app trả lời |
| --- | --- | --- |
| Trước khi làm | Bây giờ làm gì? | Đưa việc vừa dừng và bước tiếp theo lên đầu. Cho bấm giờ ngay cả khi chưa đặt tên. |
| Đang làm | Tôi đã làm bao lâu? | Hiện tên một việc, thời gian phiên hiện tại và hai nút Dừng, Hoàn thành. |
| Cuối ngày | Hôm nay tôi đã làm được gì? | Cho xem tổng giờ, việc đã xong, việc còn dở và lịch đóng góp theo ngày. |

### Phạm vi bản đầu

- **P0 · Bắt buộc.** Toàn bộ yêu cầu FR, quy tắc dữ liệu, giao diện và tiêu chí nghiệm thu trong tài liệu. Chỉ xem bản đầu là hoàn tất khi các ca kiểm thử tương ứng đạt.
- **P1 · Để sau.** Nhãn môn học, việc lặp lại, đồng bộ nhiều máy, chủ đề theo mùa, xuất CSV và cảnh giới trang trí. Chỉ thêm khi có yêu cầu riêng.
- **Loại khỏi luồng chính.** Pomodoro bắt buộc, chuông hết giờ, chặn giải trí, phạt mất chuỗi, bảng xếp hạng và màn hình nhận thưởng cần bấm xác nhận.

### Nền tảng đề xuất

Bản đầu là ứng dụng desktop tiếng Việt cho Windows 10/11 x64. Cài bằng tệp `.exe`, mở từ menu Start và dùng ngay khi máy không có mạng. Mỗi tài khoản Windows có kho SQLite riêng. Mọi chức năng chính chạy tại máy, không yêu cầu trình duyệt, máy chủ hoặc tài khoản trực tuyến. Múi giờ tính ngày cố định là `Asia/Ho_Chi_Minh`.

> Giờ đã ghi thể hiện khoảng thời gian người dùng tự bấm. App không suy đoán mức độ tập trung hay chất lượng học từ số phút.

## 02. Một buổi học điển hình

**Tình huống mẫu.** Tôi muốn soạn dàn ý chương 2 và vẽ sơ đồ tư duy. Tôi ghim cả hai việc vào Hôm nay. Khi mở tài liệu bên cạnh, tôi ẩn Kiếm Tâm xuống khay hệ thống và có thể dừng giờ ngay từ đó.

| Giờ | Tôi làm gì | Phản hồi mong đợi |
| --- | --- | --- |
| 08:10 | Bấm Bắt đầu ở việc “Soạn dàn ý chương 2”. | Đồng hồ chạy từ 00:00:00. Tôi có thể chuyển sang tài liệu ngay. |
| 08:28 | Có việc đột xuất. Tôi chọn Dừng từ khay hệ thống. | Lưu 18 phút. Việc còn mở. Tôi có thể ghi “Tiếp từ ví dụ thứ hai”. |
| 08:40 | Trở lại và bấm Làm tiếp. | Phiên mới bắt đầu từ 0. Tổng của việc vẫn giữ 18 phút trước đó. |
| 09:05 | Tôi vượt mốc 25 phút của phiên mới. | Không có âm thanh, hộp thoại, đổi màn hình hay lời mời nghỉ. |
| 09:12 | Xong dàn ý, tôi bấm Hoàn thành. | Lưu thêm 32 phút. Việc đầu có tổng 50 phút. Tôi chọn Nghỉ ngay. |
| 09:20 | Bấm Bắt đầu ở việc “Vẽ sơ đồ tư duy”. | Khoảng nghỉ tám phút không được tính vào thời gian làm việc. |
| 09:35 | Bấm Hoàn thành rồi mở Nhật ký. | Hiện 1 giờ 05 phút, 2 việc xong, 3 phiên. Ô hôm nay ở mức 3. |

### Cách giúp người dùng quay lại

- **Khi đang có đà**, app giữ nguyên màn hình và để người dùng làm tiếp bao lâu tùy ý. Có thể bắt đầu việc khác ngay khi vừa xong.
- **Khi bị gián đoạn**, chỉ cần bấm Dừng. Dòng ghi chú “Lần tới làm gì?” xuất hiện sau khi lưu, được phép bỏ qua. Khi quay lại, người dùng thấy đúng việc và ghi chú đó.
- **Khi cần nghỉ**, người dùng có thể ẩn cửa sổ sau khi dừng giờ. Nút Nghỉ ngay chỉ thu gọn danh sách và làm dịu nền. Không có bài tập, đồng hồ đếm ngược hay yêu cầu phải quay lại.

> Đối chiếu số liệu bằng tay với buổi học trên. Tổng thời gian từ 08:10 đến 09:35 là 85 phút. Trừ 12 phút gián đoạn và 8 phút nghỉ, thời gian đã ghi còn 65 phút.

## 03. Quản lý việc hằng ngày

**Hôm nay** là danh sách ngắn do người dùng tự chọn. **Kho việc** lưu mọi việc đã tạo để tìm lại, sửa, mở lại hoặc cất đi. Trạng thái của việc và trạng thái đồng hồ được quản lý riêng.

| Mã | Thao tác | Hành vi bắt buộc |
| --- | --- | --- |
| FR-01 | Thêm nhanh | Nhập tên rồi Enter hoặc bấm Thêm. Tên dài 1–120 ký tự sau khi cắt khoảng trắng hai đầu. Từ Hôm nay, việc mới được ghim ngay. Từ Kho việc, mặc định chưa ghim. |
| FR-02 | Sửa việc | Sửa tên và ghi chú “Lần tới làm gì?” tối đa 500 ký tự. Cho sửa cả lúc đang chạy. Tất cả phiên vẫn gắn với cùng ID. Cho phép trùng tên. |
| FR-03 | Chọn việc | Ghim hoặc bỏ ghim một việc mở. Việc được ghim gần nhất nằm đầu danh sách. Hiện trước ba việc bên dưới vùng chính, có nút Xem thêm nếu còn. Bỏ ghim không dừng giờ. |
| FR-04 | Tìm lại | Tìm theo một phần tên, bỏ qua hoa thường và dấu tiếng Việt, kể cả đ/Đ. Lọc Đang mở, Đã xong, Lưu trữ. Mở chi tiết để xem tổng thời gian, ghi chú và lịch sử phiên. |
| FR-05 | Lưu trữ | Cất hoặc khôi phục việc mà không thay đổi thời gian đã ghi. Cất việc sẽ bỏ ghim. Nếu đang chạy, yêu cầu Dừng trước. Bản đầu không xóa vĩnh viễn việc. |
| FR-06 | Mở lại | Việc đã xong có thể mở lại. Xóa mốc hoàn thành hiện tại, giữ lịch sử giờ, đưa về nhóm Đang mở và chưa ghim. Phải khôi phục việc đã cất trước khi mở lại. |

### Thứ tự ưu tiên trên màn hình Hôm nay

1. Nếu có phiên đang chạy, đặt việc đó ở vùng chính. Nếu không, ưu tiên việc mở, chưa cất có phiên kết thúc gần nhất. Hiện ghi chú và nút Làm tiếp.
2. Nếu chưa từng bấm giờ cho việc nào còn mở, chọn việc ghim đầu tiên. Nếu không có, hiện ô thêm việc và Bấm giờ nhanh. Luôn có đường vào Kho việc.
3. Bên dưới là các việc ghim còn lại, không lặp việc ở vùng chính. Dòng Đã xong hôm nay thu gọn mặc định. Qua nửa đêm, các việc ghim còn dở vẫn ở đó.

> Gợi ý trong ô thêm việc là “Ví dụ, vẽ xong sơ đồ tư duy”. Chỉ tên việc là bắt buộc. Người dùng không cần đặt hạn, chọn dự án hoặc ước lượng thời gian.

## 04. Đồng hồ và khoảng nghỉ

**Quy tắc cốt lõi.** Tại mọi thời điểm, trong cùng kho dữ liệu chỉ có tối đa một phiên đang chạy. Một phiên là khoảng thời gian liên tục của một việc. Dừng rồi làm tiếp tạo hai phiên riêng. Một việc có thể có bất kỳ số phiên nào.

| Mã | Ý định | Kết quả sau một lần bấm |
| --- | --- | --- |
| FR-07 | Bắt đầu / Làm tiếp | Với việc mở chưa cất, tạo phiên mới tại thời điểm bấm. Đồng hồ đếm lên theo giây. Bấm lặp trên cùng việc đang chạy giữ nguyên mốc bắt đầu. |
| FR-08 | Bấm giờ nhanh | Khi đồng hồ rảnh, một lần bấm tạo việc mở tên “Việc chưa đặt tên” và chạy ngay trong cùng giao dịch. Mỗi lần hợp lệ tạo một việc riêng. Đổi tên sau được. |
| FR-09 | Dừng | Chốt phiên tại thời điểm bấm và lưu ngay. Việc vẫn mở. Hiện “Đã lưu 18 phút” theo số thực, kèm tùy chọn ghi bước tiếp theo. Không mở hộp thoại bắt buộc. |
| FR-10 | Hoàn thành | Nếu chính việc này đang chạy, chốt phiên và đánh dấu xong cùng lúc. Nếu việc chưa chạy hoặc đã dừng, chỉ đánh dấu xong. Gỡ ghim, ghi thời điểm xong. Không tạo phiên giả. |
| FR-11 | Chuyển sang B | Khi A chạy, nút của việc mở B ghi “Chuyển sang”. Một lần bấm chốt A rồi mở B cùng mốc thời gian. A còn mở. Nếu lưu B lỗi, giữ A đang chạy. |
| FR-12 | Nghỉ tự do | Khi đồng hồ đã dừng, cho chọn Nghỉ ngay. Hiện cảnh tĩnh và nút Quay lại. Rời cảnh nghỉ trở về Hôm nay, không tự chạy giờ. Không cộng thời gian nghỉ. |

### Phản hồi theo trạng thái

- **Đang chạy.** Dùng số đều chiều rộng, dạng `HH:MM:SS`, giờ có thể vượt 99. Nút chính Dừng và nút Hoàn thành nằm cạnh nhau, có nhãn rõ. Các màn hình khác vẫn có thanh nhỏ hiện tên, giờ và Dừng.
- **Vừa xong.** Hiện “Đã xong · 50 phút cho việc này” theo tổng thực tế và hai lựa chọn Nghỉ ngay, Chọn việc tiếp. Khi xong việc ghim cuối cùng, thêm dòng “Bạn đã xong các việc đã chọn”. Nếu vẫn chạy việc khác, chỉ xác nhận nhỏ và giữ nguyên đồng hồ đó.
- **Không có thao tác.** Không tự dừng, tự chạy việc kế tiếp, điều hướng, phát chuông hay nhắc theo chu kỳ. Thu nhỏ hoặc ẩn cửa sổ vẫn tính giờ. Quy tắc thoát ở mục 10.

## 05. Khôi phục và sửa giờ

**Mỗi lần bấm phải lưu được.** Giao diện chỉ báo thành công khi giao dịch đã ghi xong. Lấy mốc thời gian khi nhận thao tác, không lấy lúc hiệu ứng kết thúc.

| Mã | Tình huống | Cách xử lý |
| --- | --- | --- |
| FR-13 | Ngủ máy, mất điện, lỗi ứng dụng | Lưu ngay ID và mốc bắt đầu. Khi máy thức hoặc app mở lại sau sự cố, tính thời gian từ mốc đã lưu, kể cả lúc máy ngủ hay tắt. Hiện giờ bắt đầu và cho sửa giờ dừng theo FR-14. Không cộng dồn theo nhịp vẽ màn hình. |
| FR-14 | Quên dừng | Khi trở lại cửa sổ mà phiên còn chạy, hiện giờ bắt đầu và nút Sửa giờ dừng. Nếu lúc quay lại phiên đã đạt 4 giờ, thêm lời nhắc nhẹ trong cùng vùng. Không bật hộp thoại hoặc tự cắt giờ. |
| FR-15 | Sửa phiên | Từ Nhật ký hoặc chi tiết việc, sửa giờ bắt đầu và kết thúc của phiên đã đóng. Với phiên đang chạy, cho chốt tại giờ kết thúc do người dùng chọn. Hiện thời lượng trước và sau khi sửa. Hủy giữ nguyên dữ liệu. |
| FR-16 | Bấm nhầm | Cho xóa một phiên đã đóng sau khi xác nhận tên việc, ngày và thời lượng. Không xóa việc, không đổi trạng thái hoàn thành. Ngay sau sửa hoặc xóa, tính lại mọi tổng và ô lịch liên quan. |
| FR-17 | Lệnh đến gần nhau | Cửa sổ, phím tắt và khay hệ thống dùng chung một dịch vụ đồng hồ. Mỗi lệnh mang ID phiên đang thấy hoặc null nếu rảnh. Chặn bấm lặp. Kiểm tra lại ID trong giao dịch ghi. Nếu đã đổi, bỏ lệnh cũ và cập nhật giao diện. |

### Ràng buộc thời gian

Dùng khoảng nửa mở `[startMs, endMs)`. Hai phiên có thể chạm đầu mút. Cấm chồng lấn trên tất cả các việc, kể cả việc đã cất. Phiên đang chạy chiếm khoảng từ lúc bắt đầu đến vô hạn khi kiểm tra trùng. Khi sửa, loại chính phiên đang sửa ra khỏi phép kiểm tra.

Khi nhập tay, dùng ngày giờ Việt Nam đến giây. Mốc không sửa giữ nguyên mili giây. Bắt buộc `startMs < endMs <= nowMs`. Nếu trùng, báo rõ việc và khung giờ gây trùng. Nếu bấm Dừng đúng cùng mili giây bắt đầu, bỏ phiên rỗng và vẫn thực hiện ý định của người dùng.

> Nếu đồng hồ máy lùi về trước mốc bắt đầu, hiện 00:00:00 và hướng dẫn kiểm tra giờ hệ thống. Giữ phiên gốc, chặn ghi mốc sai và cho thử lại. Nếu ghi thất bại, giữ dữ liệu đã lưu gần nhất và cho thử lại với mốc bấm ban đầu.

## 06. Nhật ký và lịch đóng góp

**Thời gian và kết quả là hai chỉ số riêng.** Một buổi đọc tài liệu vẫn được ghi nhận dù chưa hoàn thành việc nào. Việc hoàn thành mà không bấm giờ cũng hiện trong nhật ký.

| Mã | Thành phần | Nội dung và tương tác |
| --- | --- | --- |
| FR-18 | Tổng hôm nay | Hiện thời gian đã ghi, số việc xong và số phiên có phần giao với ngày. Khi đang chạy, cộng tạm đến hiện tại và ghi “Đang tính”. Tự đổi ngày lúc 00:00 hoặc khi cửa sổ hiện lại. |
| FR-19 | Bảy ngày gần nhất | Bảy cột từ sáu ngày trước đến hôm nay, kể cả ngày trống. Cùng một thang đo từ 0 đến giá trị lớn nhất. Chọn cột để xem ngày đó. Nếu cả tuần trống, hiện đường gốc và số 0. |
| FR-20 | Lịch đóng góp | Hiện 53 cột tuần, kết thúc ở tuần hiện tại. Mỗi cột từ thứ Hai đến Chủ nhật. Ngày tương lai để trống, không chọn được. Nếu thiếu chỗ, chỉ cuộn ngang vùng lịch và mở ở tuần mới nhất. |
| FR-21 | Chi tiết ngày | Chọn ô hoặc nhập ngày trong bộ chọn để xem tổng giờ, thời lượng từng việc, từng đoạn phiên theo giờ, việc đã xong. Chọn đoạn để sửa phiên gốc. Ngày trống hiện “Chưa ghi thời gian cho ngày này”. |

### Một ngày được tính thế nào?

Với ngày D, lấy a là 00:00 của D và b là 00:00 ngày kế tiếp theo giờ Việt Nam. Với mỗi phiên, s là lúc bắt đầu và e là lúc dừng hoặc thời điểm xem nếu còn chạy.

```text
phanTrongNgayMs = max(0, min(e, b) - max(s, a))
tongNgayMs = sum(phanTrongNgayMs)
```

Cộng mili giây trước khi hiển thị. Đồng hồ và chi tiết dùng giây nguyên, bỏ phần lẻ sau khi cộng. Tổng rút gọn dưới một phút ghi “< 1 phút” nếu dương. Từ một phút trở lên hiển thị giờ và phút nguyên. Một phiên 23:50–00:15 góp 10 phút hôm trước và 15 phút hôm sau, vẫn chỉ có một bản ghi gốc.

### Mức sáng của ô lịch

**Mức 0** bằng 0. **Mức 1** trên 0 và dưới 30 phút. **Mức 2** từ 30 đến dưới 60 phút. **Mức 3** từ 60 đến dưới 120 phút. **Mức 4** từ 120 phút. Phân mức bằng tổng chưa làm tròn.

Số việc xong bằng số ID việc có `completedAt` thuộc ngày đó, gồm cả việc đã cất. Mở lại việc sẽ gỡ lần xong cũ. Ngày có việc xong được chấm dấu nhỏ độc lập với màu. Ô có nhãn ngày, thời gian và số việc xong khi bấm, rê chuột hoặc dùng bàn phím.

## 07. Giao diện Kiếm Tâm

**Hướng mỹ thuật.** Khung cảnh nhìn từ đỉnh núi lúc trăng lên, xa xa là mái lầu cổ. Dùng các lớp núi thủy mặc, trăng ngà, một thanh kiếm mảnh và đốm sáng như đom đóm. Dành vùng trời tối, ít chi tiết cho chữ số. Chất tu tiên nằm ở cảnh vật và chuyển động. Nút thao tác luôn dùng tiếng Việt quen thuộc.

| Mã | Khu vực | Đặc tả bố cục |
| --- | --- | --- |
| FR-22 | Cửa sổ chính | Giữ các nút thu nhỏ, phóng to, đóng và thanh điều hướng Hôm nay, Kho việc, Nhật ký, Cài đặt. Từ 960 DIP, hiển thị cảnh núi và đồng hồ phía trên. Hai cột bên dưới dành 60% cho danh sách việc và 40% cho thống kê. |
| FR-23 | Cửa sổ hẹp | Dưới 960 DIP, chuyển thành một cột. Đặt tên việc, đồng hồ và nút thao tác trên danh sách. Giữ Dừng trong tầm bấm khi cuộn. Nhớ kích thước và vị trí cửa sổ. Nếu màn hình cũ bị ngắt, đưa cửa sổ về vùng nhìn thấy. |
| FR-24 | Chuyển động | Bắt đầu làm sáng viền kiếm một lần. Hoàn thành làm một vệt sáng lướt qua trong tối đa 600 ms. Khi làm việc, nền đứng yên. Chế độ Giảm chuyển động tắt hiệu ứng ngay và tôn trọng cài đặt giảm chuyển động của hệ điều hành. |

### Màu và chữ

| Vai trò | Mã màu đề xuất | Quy tắc |
| --- | --- | --- |
| Nền và bề mặt | `#081823` · `#102D38` | Phủ lớp tối sau chữ. Đặt tranh ở rìa phải, thu gọn tranh trên màn hình nhỏ. |
| Chữ chính và phụ | `#EFF8F3` · `#B4CEC9` | Tiêu đề Lora, nội dung Inter hoặc phông thay thế đủ dấu tiếng Việt. Thân chữ từ 16 DIP. |
| Ngọc và vàng | `#79E1BE` · `#F3D398` | Nút chính nền ngọc chữ tối. Vàng cho dấu hoàn thành, trăng và chi tiết kiếm. |
| Năm mức lịch | `#203945` · `#205D60` · `#2B927F` · `#60CEAA` · `#B4F4D3` | Luôn kèm chú giải ít đến nhiều và số liệu khi chọn. Hôm nay có viền riêng. |

> Bố cục dùng DIP, đơn vị hiển thị độc lập với mật độ điểm ảnh. Chữ số đồng hồ tối thiểu 48 DIP ở cửa sổ hẹp và 72 DIP ở cửa sổ rộng. Tên dài có thể rút gọn kèm cách xem đủ. Luôn giữ nút Dừng trong vùng nhìn đầu tiên.

## 08. Mô hình dữ liệu

**Nguồn tính giờ duy nhất là các phiên.** Không cần lưu bản sao tổng giờ vào từng việc hoặc từng ngày. Có thể giữ bộ nhớ đệm cho thống kê nếu có cách làm mới khi dữ liệu thay đổi và khi sang ngày.

| Bản ghi | Trường bắt buộc | Ý nghĩa và ràng buộc |
| --- | --- | --- |
| Task | `id`, `title`, `nextStep` | ID chuỗi duy nhất và bất biến. Tiêu đề theo FR-01. Ghi chú mặc định là chuỗi rỗng. |
| Task | `createdAt`, `updatedAt`, `pinnedAt`, `completedAt`, `archivedAt` | Hai mốc đầu luôn có giá trị. Ba mốc sau có thể null. Chỉ việc chưa xong và chưa cất được ghim. Khi lưu trữ, vẫn giữ mốc hoàn thành. |
| Session | `id`, `taskId`, `startMs`, `endMs` | ID chuỗi duy nhất. taskId phải tồn tại. endMs bằng null là đang chạy. Phiên đang chạy chỉ thuộc việc mở, chưa cất. |
| Settings | `timeZone`, `reduceMotion` | Múi giờ cố định theo mục 01. Giảm chuyển động kiểu boolean, mặc định false. Hiệu ứng chỉ bật nếu cả app và hệ điều hành đều cho phép. |
| Backup | `schemaVersion`, `exportedAt`, `tasks`, `sessions`, `settings` | Phiên bản lược đồ là số nguyên 1. Hai danh sách chứa đúng các bản ghi trên. Cài đặt là một đối tượng. |

### Quan hệ và cách ghi

- Tất cả thời điểm dùng số nguyên mili giây kể từ Unix epoch. Một việc có từ 0 đến nhiều phiên. Không dùng tên việc làm khóa. Không suy ra xong việc từ thao tác Dừng.
- Trong một giao dịch ghi, kiểm tra phiên đang mở, điều kiện của việc và các khoảng giờ bị ảnh hưởng. Ghi đồng thời thay đổi của việc và phiên. Cập nhật updatedAt khi thay đổi việc hoặc phiên của nó. Sau khi lưu thành công, cập nhật cửa sổ và khay hệ thống.
- Khi hiện lại cửa sổ, đọc trạng thái từ SQLite. Lệnh Dừng cũ chỉ có thể tác động đúng ID phiên. Bỏ lệnh sửa nếu phiên gốc đã đổi. Dùng khóa ngoại và giới hạn tối đa một dòng có `endMs` bằng null tại cơ sở dữ liệu.
- Thứ tự mặc định trong Kho việc là cập nhật gần nhất trước. Khi thứ tự theo thời gian bằng nhau, sắp theo ID tăng dần để kết quả ổn định. Tra cứu thường dùng theo taskId, startMs và endMs.

> Ví dụ chuyển việc ở 09:20:00.000. Phiên A kết thúc lúc 09:20:00.000 và phiên B bắt đầu đúng mốc đó. Không có giây nào được tính cho cả hai.

## 09. Sao lưu và chất lượng

### Dữ liệu do người dùng quản lý

**FR-25 · Xuất bản sao.** Trong Cài đặt, cho xem thư mục dữ liệu và chọn nơi lưu tệp JSON UTF-8 bằng hộp thoại Windows. Ghi cả việc đã cất và cài đặt. Nếu còn phiên chạy, giữ nguyên phiên và mời người dùng bấm Dừng trước khi xuất hoặc nhập. Hủy hộp thoại không thay đổi dữ liệu.

**FR-26 · Khôi phục.** Dùng hộp thoại Mở tệp. Chỉ nhận bản sao phiên bản 1 với các phiên đã đóng. Kiểm tra kiểu, trường bắt buộc, độ dài, ID trùng, liên kết, mốc hợp lệ không ở tương lai, trạng thái và giao nhau. Hiện số việc, số phiên, khoảng ngày và cảnh báo thay thế toàn bộ dữ liệu. Cho lưu bản hiện tại trước khi xác nhận. Hủy, tệp lỗi hoặc lỗi ghi phải giữ nguyên toàn bộ dữ liệu cũ. Kiểm tra lại đồng hồ trước khi ghi.

### Mẫu JSON hợp lệ cho một việc đã dừng

```json
{
  "schemaVersion": 1,
  "exportedAt": 1797730200000,
  "settings": {"timeZone": "Asia/Ho_Chi_Minh", "reduceMotion": false},
  "tasks": [{
    "id": "t1", "title": "Vẽ sơ đồ tư duy", "nextStep": "Thêm ví dụ",
    "createdAt": 1797728400000, "updatedAt": 1797729300000,
    "pinnedAt": 1797728400000, "completedAt": null, "archivedAt": null
  }],
  "sessions": [{
    "id": "s1", "taskId": "t1",
    "startMs": 1797728400000, "endMs": 1797729300000
  }]
}
```

### Tiêu chí phi chức năng

- **NFR-01 · Ngoại tuyến.** Dùng SQLite và đóng gói sẵn phông, tranh cùng tài nguyên giao diện. Hoạt động ngay lần mở đầu tiên khi mất mạng. Không thu thập phân tích hay gửi nội dung việc ra ngoài máy. Hiển thị dữ liệu nhập dưới dạng văn bản thuần.
- **NFR-02 · Tốc độ.** Trên Windows, dùng bản Release đã cài với 1.000 việc và 10.000 phiên, ít nhất 19/20 lần Bắt đầu hoặc Dừng phải phản hồi trong 200 ms. Mở lịch đã có dữ liệu trong 1 giây. Ghi rõ cấu hình máy thử.
- **NFR-03 · Khả năng sử dụng.** Vùng bấm nút chính tối thiểu 44 × 44 DIP. Ô lịch nhỏ có bộ chọn ngày thay thế. Tương phản chữ thường tối thiểu 4,5:1. Có dấu tiêu điểm, dùng được bằng bàn phím. Trình đọc màn hình chỉ thông báo đổi trạng thái, không đọc từng giây.

## 10. Tích hợp Windows

**Mục tiêu.** Có thể mở app từ menu Start, thu gọn để làm việc ở ứng dụng khác và dừng giờ ngay từ khay hệ thống cạnh đồng hồ Windows. Dùng chung dữ liệu và quy tắc tính giờ cho mọi cách thao tác.

| Mã | Thành phần | Yêu cầu desktop |
| --- | --- | --- |
| FR-27 | Cài đặt | Cung cấp bộ cài `KiemTam-Setup-x64.exe` kèm môi trường chạy. Cài cho người dùng hiện tại, tạo lối tắt trong menu Start và mục gỡ cài đặt. Cài và mở lần đầu được khi ngoại tuyến. |
| FR-28 | Mở ứng dụng | Chỉ chạy một bản cho mỗi người dùng Windows. Mở lối tắt lần nữa sẽ hiện và đưa cửa sổ hiện có lên trước, giữ nguyên phiên và nội dung đang nhập. |
| FR-29 | Thu nhỏ và ẩn | Nút thu nhỏ đưa cửa sổ xuống thanh tác vụ. Nút X hoặc Alt+F4 ẩn vào khay hệ thống, kể cả khi đang bấm giờ. Lần đầu giải thích cách mở lại và thoát. Nếu khay không khả dụng, thu nhỏ xuống thanh tác vụ. |
| FR-30 | Khay và phím tắt | Bấm biểu tượng để hiện cửa sổ. Khi rê chuột, hiện việc và trạng thái. Menu chuột phải có Mở Kiếm Tâm, Dừng khi đang chạy, Thoát. Dừng lưu ngay và giữ việc mở. Trong cửa sổ, Ctrl+N mở ô thêm việc. F8 dừng hoặc bắt đầu việc chính nếu có. Bỏ qua F8 khi đang nhập, mở hộp thoại hoặc giữ phím. |
| FR-31 | Thoát hẳn | Chọn Thoát từ khay hoặc Cài đặt. Khi rảnh, đóng ngay. Nếu đang chạy, cho chọn Dừng và thoát hoặc Hủy. Chốt tại lúc xác nhận, giữ việc mở. Nếu ghi lỗi, giữ app và phiên, báo lỗi để thử lại. Khi bị buộc đóng, áp dụng FR-13. |
| FR-32 | Dữ liệu cá nhân | Lưu `kiem-tam.db` trong `%LOCALAPPDATA%\KiemTam` của người dùng. Trước khi nâng cấp lược đồ, tạo bản sao nhất quán và hoàn tác nếu lỗi. Cập nhật, gỡ hoặc cài lại phải giữ dữ liệu. |

### Kiểm thử riêng cho desktop

| Ca | Thao tác | Kết quả bắt buộc |
| --- | --- | --- |
| TC-25 | FR-27 · Cài trên máy sạch đã ngắt mạng. | Mở từ Start được ngay. Có mục gỡ cài đặt. |
| TC-26 | FR-28 · Chạy A, ẩn app, mở lại hai lần. | Một cửa sổ, một biểu tượng khay, cùng phiên A. |
| TC-27 | FR-29 · Thử thu nhỏ, X và Alt+F4. | Đúng vị trí đã quy định. Giờ vẫn chạy. |
| TC-28 | FR-30 · Thử Ctrl+N, F8, Dừng từ khay. | F8 không can thiệp lúc nhập. Chỉ lưu một phiên. |
| TC-29 | FR-31 · Thử Hủy, lỗi lưu rồi xác nhận. | Chỉ thoát sau khi lưu. Mở lại thấy việc còn dở. |
| TC-30 | FR-32 · Thử lỗi nâng cấp, gỡ và cài lại. | Khôi phục được kho cũ, đúng số việc và giờ. |

## 11. Kiểm thử luồng làm việc

Dùng đồng hồ giả lập cho các ca liên quan đến thời gian. Trừ khi có ghi khác, mỗi ca bắt đầu với kho dữ liệu riêng, đúng giờ Việt Nam. A và B là hai việc mở. Các mã ở cột đầu liên kết ca kiểm thử với yêu cầu tương ứng.

| Ca và yêu cầu | Thiết lập và thao tác | Kết quả bắt buộc |
| --- | --- | --- |
| TC-01 · FR-01 | Trong kho trống, thử tên chỉ có dấu cách, tên 121 ký tự rồi nhập “  Vẽ sơ đồ  ” và Enter. | Hai tên đầu bị từ chối có hướng dẫn. Chỉ tạo một việc “Vẽ sơ đồ”, đã ghim. Không có dữ liệu mẫu. |
| TC-02 · FR-02, 04 | Đang chạy A, đổi tên thành “Đọc chương hai”, thêm ghi chú, tìm “doc chuong hai”. | Tìm được A. ID, thời điểm bắt đầu và giờ đã ghi không thay đổi. Ghi chú còn sau khi mở lại app. |
| TC-03 · FR-03 | Ghim 5 việc, bỏ ghim việc đang chạy rồi qua 00:00. | Phiên tiếp tục. Bốn việc còn ghim vẫn có mặt, ba việc đầu hiện trước, việc còn lại xem qua Xem thêm. |
| TC-04 · FR-05, 06 | Thử cất A đang chạy. Sau đó hoàn thành, cất, khôi phục và mở lại. | Lần đầu bị chặn. Cất và khôi phục giữ nguyên giờ và lần xong. Mở lại bỏ mốc xong, không mất phiên. |
| TC-05 · FR-07, 09 | Chạy A 18 phút, Dừng, nghỉ 12 phút, Làm tiếp 32 phút rồi Dừng. | Trước lúc dừng, đồng hồ chỉ 00:32:00. Tổng A là 50 phút. Sau Dừng có hai phiên đã đóng và A còn mở. |
| TC-06 · FR-08 | Kho trống, bấm đúp Bấm giờ nhanh rồi đổi tên việc. | Tạo đúng một việc và một phiên đang chạy. Đổi tên giữ nguyên mốc giờ. |
| TC-07 · FR-10 | A là việc ghim cuối, chạy 14 phút. Bấm Hoàn thành A hai lần liên tiếp. | Một phiên 14 phút, một việc xong, không còn phiên chạy. Báo xong nhóm đã chọn và cho nghỉ hoặc làm tiếp. |
| TC-08 · FR-10 | A đang chạy, đánh dấu B xong mà B chưa từng chạy. | A tiếp tục, B có 0 phút và được tính một lần hoàn thành. Không hiện lời mời nghỉ che A. |
| TC-09 · FR-11 | 09:00 chạy A, 09:20 chuyển B, 09:30 dừng B. | A còn mở với 20 phút, B có 10 phút. Hai phiên chung mốc 09:20, tổng đúng 30 phút. |
| TC-10 · FR-12 | Để A chạy 55 phút, hoàn thành, chọn Nghỉ ngay 17 phút rồi Quay lại. | Không có ngắt ở phút 25 hay 50. Lúc quay lại vẫn là 55 phút, không có phiên tự chạy. |
| TC-11 · FR-13, 14 | Chạy A lúc 08:00, buộc đóng tiến trình, mở lại lúc 12:10 và chọn chốt tại 09:00. | Trước khi sửa hiển thị 04:10:00 và gợi ý kiểm tra. Sau sửa, chỉ ghi 60 phút. |
| TC-12 · FR-17 | Khi A chạy, mô phỏng lệnh Dừng từ khay đến muộn sau khi chuyển sang B. | Lệnh cũ không dừng B. Cửa sổ và khay đều hiện B đang chạy. Nếu giao dịch chuyển việc lỗi thì A vẫn chạy. |

## 12. Kiểm thử dữ liệu và giao diện

Kiểm tra cả giá trị lưu, số hiển thị và dữ liệu sau khi khởi động lại app. Với ca có lỗi, chụp trạng thái dữ liệu trước và sau để chứng minh các bản ghi hợp lệ vẫn nguyên vẹn.

| Ca và yêu cầu | Thiết lập và thao tác | Kết quả bắt buộc |
| --- | --- | --- |
| TC-13 · FR-15, 16 | A từ 08:00 đến 09:00, B từ 09:00 đến 09:30. Sửa A đến 09:01, rồi 08:40, sau đó xóa B. | Từ chối 09:01 và chỉ ra B. Sau sửa hợp lệ tổng là 70 phút. Sau xác nhận xóa còn 40 phút. Bản ghi việc B vẫn còn. |
| TC-14 · FR-13, 15 | Cho giờ hệ thống lùi trước lúc bắt đầu. Thử chốt phiên. Thử lưu giờ dừng ở tương lai. | Không có số âm hoặc dữ liệu mới sai. Có thông báo. Khi giờ hợp lệ trở lại, có thể Dừng bình thường. |
| TC-15 · FR-18, 21 | Bắt đầu lúc 23:50, qua 00:00 và dừng 00:15. Chọn lần lượt hai ngày. | Hôm trước 10 phút, hôm sau 15 phút. Mỗi ngày thấy một đoạn, chi tiết việc có đúng một phiên 25 phút. |
| TC-16 · FR-20 | Tạo lần lượt tổng 0, 1 giây, 29:59, 30:00, 59:59, 60:00, 119:59 và 120:00 theo phút:giây. | Mức màu tương ứng là 0, 1, 1, 2, 2, 3, 3, 4. Hai phiên 30 giây cùng ngày hiển thị tổng 1 phút. |
| TC-17 · FR-18–21 | Chạy kịch bản mục 02 trên kho sạch. Chọn hôm nay từ cột và từ lịch. | Cả hai cho 65 phút, 2 việc xong, 3 phiên. Mức 3 có dấu hoàn thành. Bảy ngày đủ bảy cột. |
| TC-18 · FR-19–21 | Tuần không có phiên. Hôm nay hoàn thành một việc không bấm giờ. Thử chọn ngày mai. | Bảy cột bằng 0. Ô hôm nay mức 0 có dấu hoàn thành. Không thể chọn ngày tương lai. |
| TC-19 · FR-22, 23 | Thử cửa sổ 800 × 560 và 1280 × 800 DIP với tên dài 120 ký tự. Thử tỷ lệ 100%, 150% và tháo màn hình phụ. | Đúng số cột, không chồng chữ. Xem đủ tên, luôn bấm Dừng được. Cửa sổ hiện trên màn hình còn kết nối. |
| TC-20 · FR-24, NFR-03 | Bật giảm chuyển động. Tạo, chạy và dừng việc, chọn ngày chỉ bằng bàn phím. | Không có hiệu ứng. Thấy tiêu điểm ở mọi bước. Kiểm tra nhãn, kích thước nút và độ tương phản. |
| TC-21 · FR-25, 26 | Xuất khi đang chạy, sau đó Dừng, xuất, nhập lại vào kho trống. Thử thêm mẫu JSON ở mục 09. | Chặn lần đầu. Lần sau khôi phục đúng tên, ghi chú, trạng thái và mọi tổng. Mẫu cho 15 phút ngày 20/12/2026. |
| TC-22 · FR-26 | Nhập tệp sai phiên bản, thiếu việc tham chiếu, trùng phiên, hoặc hủy lúc xem trước. Mô phỏng lỗi giữa lúc ghi. | Tệp sai có lý do cụ thể. Không thay thế một phần. Dữ liệu ban đầu còn nguyên trong cả năm trường hợp. |
| TC-23 · NFR-01 | Mở lần đầu khi mất mạng, thêm việc, chạy, dừng, xem lịch và khởi động lại ứng dụng. | Đủ giao diện, đúng thời gian. Không gửi nội dung việc ra mạng. Giả lập hết dung lượng phải báo lỗi lưu. |
| TC-24 · NFR-02 | Chạy bộ dữ liệu và số lần đo tại mục 09. | Đạt giới hạn phản hồi và mở lịch. Báo cáo thông số máy, thời gian từng lần và số lần đạt. |

## 13. Bàn giao cho AI coding

**Cách dùng.** Đặt tài liệu Markdown này ở thư mục gốc dự án. Dán prompt bên dưới vào công cụ coding có quyền đọc dự án. Nếu dự án đã có công nghệ và quy ước riêng, giữ lại các lựa chọn tương thích.

### Prompt khởi động

> Hãy đọc toàn bộ Kiem-Tam-SRS.md và xây Kiếm Tâm thành ứng dụng desktop tiếng Việt cho Windows 10/11 x64. Mở trực tiếp từ menu Start và hoạt động ngoại tuyến. Nếu dự án trống, dùng C# trên .NET, WPF với MVVM, Microsoft.Data.Sqlite và bộ cài EXE tự chứa. Không triển khai dưới dạng website, PWA hoặc ứng dụng cần mở trình duyệt.
>
> Kiểm tra mã hiện có, rồi triển khai ngay M1. Dùng chung một dịch vụ quản lý phiên cho cửa sổ, phím tắt và khay hệ thống. Tách phép tính thời gian khỏi giao diện để kiểm thử với đồng hồ giả. Lưu dữ liệu thật ở mỗi mốc. Giữ phạm vi P0 và làm lần lượt đến M4.
>
> Sau mỗi mốc, nêu cách chạy, tệp đã sửa, mã ca đã thử và kết quả thực tế. Trước khi bàn giao, build Release x64, tạo bộ cài, kiểm tra cài mới ngoại tuyến, mở lại, nâng cấp và gỡ ứng dụng trên Windows. Ghi rõ ca nào chưa kiểm chứng và lý do, nhất là nếu môi trường hiện tại thiếu Windows.

### Thứ tự xây dựng

| Mốc | Đầu ra chạy được | Kiểm chứng chính |
| --- | --- | --- |
| M1 | Tạo dự án desktop, lưu SQLite, tạo việc, bấm giờ, dừng, làm tiếp, hoàn thành và khôi phục sau sự cố. | TC-01, 05–07, 11. |
| M2 | Kho việc, ghim, ghi chú, chuyển việc, nghỉ và sửa phiên. Thêm khay hệ thống, phím tắt, xử lý mở lại, ẩn và thoát. | TC-02–04, 08–10, 12–14, 26–29. |
| M3 | Thống kê ngày, bảy cột, lịch đóng góp, chi tiết phiên, xuất và khôi phục dữ liệu. | TC-15–18, 21–22. |
| M4 | Hoàn thiện đồ họa, bố cục cửa sổ, khả năng truy cập, hiệu năng, bộ cài và nâng cấp dữ liệu. | TC-19–20, 23–25, 30. Chạy lại đủ 30 ca. |

### Điều kiện bàn giao

Bàn giao mã nguồn, hướng dẫn build, bộ cài `KiemTam-Setup-x64.exe`, cách sao lưu và khôi phục, kết quả 30 ca, ảnh hai kích thước cửa sổ và menu khay. Lần đầu cài trên máy sạch phải có kho trống. Khi cài lại trên máy đã dùng, phải tìm thấy dữ liệu cũ.
