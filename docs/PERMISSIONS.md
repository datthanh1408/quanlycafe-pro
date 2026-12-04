# Phân quyền Đạt Mộc Coffee

| Phạm vi | Staff | Admin |
| --- | --- | --- |
| Quầy và ca | Mở/đóng ca của mình, xem doanh thu ca, tạo đơn, thu tiền, in hóa đơn | Có thể sang quầy |
| Phục vụ | Tiếp nhận và xử lý đơn, dùng mã giảm giá, cập nhật khách, báo hết món, phục vụ bàn và lịch đặt | Có |
| Điều chỉnh đơn | Hủy theo điều kiện nghiệp vụ của Staff | Lùi trạng thái, hủy và hoàn tiền theo điều kiện nghiệp vụ |
| Quản lý quán | Chỉ thao tác vận hành | Nhân sự, danh mục, giá, công thức, kho, khuyến mãi, cấu hình bàn, cài đặt, báo cáo và nhật ký |
| API quản trị | Yêu cầu vai trò Admin | Tổng quan toàn quán, dự báo doanh thu và huấn luyện lại mô hình |

Staff là một vai trò vận hành thống nhất. Các policy Staff trong Permissions.cs kiểm tra vai trò. Các claim cũ trong dữ liệu không tạo thêm cấp nhân viên.
Khách vãng lai có thể xem thực đơn và sử dụng giỏ hàng. Customer đăng nhập để đặt đơn, quản lý hồ sơ và theo dõi đơn của mình.
