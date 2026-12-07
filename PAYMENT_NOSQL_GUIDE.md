# Chuyển đổi NoSQL (MongoDB) & Chức năng Thanh toán (Postman API)

## 1. Cấu hình NoSQL (MongoDB)

Dự án đã được chuyển đổi lớp lưu trữ từ tệp XML sang **MongoDB** thông qua `MongoDB.Driver`.

- Cấu hình kết nối trong `appsettings.json`:
  - `MongoDbSettings:ConnectionString`: `mongodb://localhost:27017`
  - `MongoDbSettings:DatabaseName`: `MobilePhoneSalesManager`
- Tự động đồng bộ dữ liệu ban đầu (`MongoDataSeeder`):
  - Khi ứng dụng khởi động, nếu các collection trong MongoDB còn trống, hệ thống tự động đọc toàn bộ dữ liệu từ thư mục `Data/*.xml` và nhập vào MongoDB:
    - `Products` (từ `DienThoai.xml`)
    - `PhoneDetails` (từ `MobileStoreDatabase.xml`)
    - `ProductReviews` (từ `ProductReviews.xml`)
    - `Invoices` (từ `HoaDon.xml`)
    - `Accounts` (từ `Accounts.xml`)
    - `BuyerOrders` (từ `BuyerOrders.xml`)
    - `StockUnits` (từ `StockUnits.xml`)
    - `Vouchers` (từ `Vouchers.xml`)
    - `SupportConversations` (từ `SupportChats.xml`)
    - `Advertisements` (từ `QuangCao.xml`)
    - `News` (từ `TinTuc.xml`)
    - `Payments` (collection mới cho giao dịch thanh toán)

## 2. Chức năng Thanh toán & REST API cho Postman

### Giao diện Web
- Trang giỏ hàng (`/DienThoai/Cart`): cho phép chọn phương thức thanh toán: `COD`, `Chuyển khoản ngân hàng (VietQR)`, `Ví điện tử MoMo`, `Cổng thanh toán VNPay`.
- Trang chi tiết đơn hàng (`/Orders/Details/{id}`): hiển thị phương thức, trạng thái thanh toán, mã giao dịch, mã QR VietQR (khi chọn chuyển khoản) và nút tạo/cập nhật mã thanh toán hoặc xác nhận thanh toán (Admin).

### Danh sách REST API (`/api/payments`)

| Phương thức | Endpoint | Mô tả |
| --- | --- | --- |
| `GET` | `/api/payments/health` | Kiểm tra kết nối MongoDB & đếm số document các collection |
| `GET` | `/api/payments/orders` | Lấy danh sách đơn hàng hiện có trong MongoDB |
| `POST` | `/api/payments/demo-order` | Tạo nhanh đơn hàng mẫu để test thanh toán trên Postman |
| `POST` | `/api/payments` | Khởi tạo giao dịch thanh toán (`COD`, `BankTransfer`, `MoMo`, `VNPay`) |
| `GET` | `/api/payments` | Liệt kê giao dịch (lọc theo `?status=...&method=...&orderId=...`) |
| `GET` | `/api/payments/{id}` | Tra cứu chi tiết theo `PaymentId` hoặc `PaymentCode` |
| `GET` | `/api/payments/order/{orderId}` | Tra cứu giao dịch thanh toán của một đơn hàng |
| `POST` | `/api/payments/{id}/confirm` | Xác nhận giao dịch thanh toán thành công (`Paid`) |
| `POST` | `/api/payments/webhook` | Mô phỏng Webhook ngân hàng/cổng thanh toán (header `x-webhook-secret: MPM-WEBHOOK-SECRET-2026`) |
| `POST` | `/api/payments/{id}/cancel` | Hủy giao dịch đang chờ (`Pending` -> `Cancelled`) |
| `POST` | `/api/payments/{id}/refund` | Hoàn tiền giao dịch đã thanh toán (`Paid` -> `Refunded`) |

## 3. Hướng dẫn test bằng Postman

1. Khởi chạy ứng dụng:
   ```powershell
   dotnet run --launch-profile http
   ```
2. Mở **Postman** → **Import** tệp:
   `Postman/MobilePhoneSalesManager_Payment_API.postman_collection.json`
3. Chạy lần lượt các request từ **1 → 11**:
   - Request **3** (`POST /api/payments/demo-order`) tự động lưu `orderId` và `amount` vào biến Collection.
   - Request **4** (`POST /api/payments`) tự động lưu `paymentId` và `paymentCode` vào biến Collection.
   - Sau đó test **6, 7, 8 (hoặc 9 - Webhook), 11 (Refund)** chỉ bằng 1 click **Send**.
