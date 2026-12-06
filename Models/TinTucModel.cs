using System.ComponentModel.DataAnnotations;

namespace QuanLyBanDienThoai.Models
{
    public class TinTucModel
    {
        public string MaTT { get; set; } = string.Empty;

        [Required(ErrorMessage = "Nhập tiêu đề bài viết.")]
        [StringLength(200, ErrorMessage = "Tiêu đề tối đa 200 ký tự.")]
        public string TieuDe { get; set; } = string.Empty;

        [Required(ErrorMessage = "Nhập tóm tắt bài viết.")]
        [StringLength(500, ErrorMessage = "Tóm tắt tối đa 500 ký tự.")]
        public string TomTat { get; set; } = string.Empty;

        [Required(ErrorMessage = "Nhập nội dung bài viết.")]
        public string NoiDung { get; set; } = string.Empty;

        [Required(ErrorMessage = "Nhập đường dẫn hình ảnh.")]
        [StringLength(500, ErrorMessage = "Đường dẫn hình ảnh tối đa 500 ký tự.")]
        public string HinhAnh { get; set; } = string.Empty;

        public DateTime NgayDang { get; set; } = DateTime.Now;

        [Required(ErrorMessage = "Chọn hoặc nhập danh mục.")]
        [StringLength(80)]
        public string DanhMuc { get; set; } = "Tin công nghệ";

        [Required(ErrorMessage = "Nhập tên tác giả.")]
        [StringLength(100)]
        public string TacGia { get; set; } = "Ban biên tập";

        [StringLength(500)]
        public string LienKetGoc { get; set; } = string.Empty;

        public int LuotXem { get; set; } = 0;
        public bool NoiBat { get; set; } = false;
    }
}
