export interface WebReview {
  id: string;
  customerName: string;
  rating: number;
  comment: string;
  createdAt: string;
}

const STORAGE_KEY = 'dormi_web_reviews_v1';

const SEED_ITEMS: Array<{ name: string; rating: number; comment: string }> = [
  { name: 'Nguyễn Minh Anh', rating: 5, comment: 'Web tìm phòng rất nhanh, lọc theo quận và giá cực kỳ tiện.' },
  { name: 'Trần Quốc Bảo', rating: 5, comment: 'Ảnh phòng trên Dormi khá sát thực tế, đi xem không bị hụt hẫng.' },
  { name: 'Lê Thảo Vy', rating: 4, comment: 'Giao diện dễ dùng, đặt lịch xem phòng trực tiếp với chủ nhà rất gọn.' },
  { name: 'Phạm Đức Huy', rating: 5, comment: 'Tính năng ghép bạn ở ghép giúp mình tìm được bạn cùng phòng hợp tính.' },
  { name: 'Võ Ngọc Hân', rating: 5, comment: 'Rất thích phần điểm tin cậy của phòng, xem là biết chủ trọ uy tín hay không.' },
  { name: 'Đặng Hoàng Nam', rating: 4, comment: 'Tìm được phòng gần ĐH Bách Khoa chỉ trong 2 ngày nhờ bộ lọc.' },
  { name: 'Bùi Thị Lan', rating: 5, comment: 'Web chạy mượt trên điện thoại, thao tác lưu phòng yêu thích tiện.' },
  { name: 'Huỳnh Tấn Phát', rating: 5, comment: 'Không bị spam tin ảo như mấy trang rao vặt khác, rất ưng.' },
  { name: 'Ngô Khánh Linh', rating: 4, comment: 'Mục chi tiết phòng ghi rõ điện nước, cọc, tiện ích nên đỡ phải hỏi nhiều.' },
  { name: 'Dương Văn Khoa', rating: 5, comment: 'Đặt lịch xem phòng xong có thông báo nhắc nhở, rất chuyên nghiệp.' },
  { name: 'Trương Mỹ Duyên', rating: 5, comment: 'Mình là tân sinh viên mới lên SG, nhờ Dormi mà thuê được phòng ưng ý.' },
  { name: 'Lý Gia Hưng', rating: 4, comment: 'Bản đồ định vị vị trí phòng chính xác, dễ ước lượng đường đi làm.' },
  { name: 'Phan Thanh Trúc', rating: 5, comment: 'Chủ trọ xác thực CCCD nên mình cảm thấy an tâm hơn hẳn khi chuyển cọc.' },
  { name: 'Vũ Đình Trọng', rating: 3, comment: 'Web ổn, nhưng mong có thêm nhiều phòng khu vực Gò Vấp hơn nữa.' },
  { name: 'Đỗ Phương Thảo', rating: 5, comment: 'Thiết kế sạch sẽ, hiện đại, không rối mắt quảng cáo.' },
  { name: 'Nguyễn Hữu Phước', rating: 5, comment: 'Nhắn tin trực tiếp với chủ trọ ngay trên web rất tiện, phản hồi nhanh.' },
  { name: 'Trần Bảo Ngọc', rating: 4, comment: 'Tính năng so sánh giá và tiện ích giúp mình chọn được phòng hợp túi tiền.' },
  { name: 'Lê Văn Tài', rating: 5, comment: 'Đã thuê được căn hộ mini ở Q.3 qua Dormi, mọi thứ minh bạch.' },
  { name: 'Phạm Quỳnh Như', rating: 5, comment: 'Rất hữu ích cho sinh viên, đặc biệt là phần cam kết chống ảnh ảo.' },
  { name: 'Hoàng Gia Bảo', rating: 4, comment: 'Tìm phòng ghép nhanh, hồ sơ bạn ở ghép hiển thị thói quen sinh hoạt rõ.' },
  { name: 'Võ Thị Thu Hà', rating: 5, comment: 'Mình thích cách web hiển thị tổng chi phí dự kiến khi dọn vào.' },
  { name: 'Đinh Công Minh', rating: 5, comment: 'Tốc độ tải trang nhanh, lọc phòng không bị giật lag.' },
  { name: 'Bùi Ngọc Ánh', rating: 4, comment: 'Hỗ trợ xem hợp đồng và lịch hẹn ngay trong tài khoản cá nhân rất tiện.' },
  { name: 'Tạ Quang Khải', rating: 5, comment: 'Trang web đáng tin cậy nhất mình từng dùng để tìm trọ ở TP.HCM.' },
  { name: 'Mai Thị Hồng', rating: 5, comment: 'Đội ngũ hỗ trợ nhiệt tình, giao diện tiếng Việt dễ hiểu.' },
  { name: 'Nguyễn Tiến Dũng', rating: 4, comment: 'Bộ lọc phòng theo trường đại học rất thực tế cho sinh viên.' },
  { name: 'Trần Thu Trang', rating: 5, comment: 'Mình đã giới thiệu Dormi cho mấy đứa bạn cùng lớp tìm trọ.' },
  { name: 'Lê Hoàng Long', rating: 5, comment: 'Thông tin phòng cập nhật liên tục, ít gặp tình trạng phòng đã cho thuê.' },
  { name: 'Phạm Minh Thư', rating: 4, comment: 'Giao diện đẹp, màu sắc dịu mắt, xem phòng ban đêm không bị chói.' },
  { name: 'Võ Văn Kiệt', rating: 5, comment: 'Tìm được phòng trọ gần RMIT giá ổn áp, chủ nhà dễ tính.' },
  { name: 'Đặng Thị Kim Oanh', rating: 5, comment: 'Quy trình xác minh 3 lớp tạo cảm giác an toàn cho người đi thuê.' },
  { name: 'Huỳnh Đức Thịnh', rating: 4, comment: 'Web tốt, mong sớm có thêm app di động để nhận thông báo tiện hơn.' },
  { name: 'Ngô Thanh Vân', rating: 5, comment: 'Rất hài lòng với trải nghiệm tìm phòng trên Dormi.' },
  { name: 'Dương Quốc Trung', rating: 5, comment: 'Không mất phí môi giới, làm việc thẳng với chủ nhà là điểm cộng lớn.' },
  { name: 'Trương Thị Bích', rating: 4, comment: 'Mục đánh giá từ người thuê trước giúp mình tránh được nhiều phòng kém.' },
  { name: 'Lý Minh Quân', rating: 5, comment: 'Tìm phòng ở Thủ Đức cực nhanh, nhiều lựa chọn cho sinh viên IT.' },
  { name: 'Phan Ngọc Mai', rating: 5, comment: 'Web có tâm, chú trọng trải nghiệm người dùng và sự minh bạch.' },
  { name: 'Vũ Hải Đăng', rating: 3, comment: 'Một số khu vực ngoại thành còn hơi ít phòng, hy vọng sẽ mở rộng thêm.' },
  { name: 'Đỗ Thị Cẩm Tú', rating: 5, comment: 'Mình thích tính năng lưu phòng yêu thích để cuối tuần đi xem một lượt.' },
  { name: 'Nguyễn Nhật Hào', rating: 5, comment: 'Trải nghiệm mượt mà từ lúc tìm kiếm đến lúc đặt lịch xem phòng.' },
  { name: 'Trần Anh Tuấn', rating: 4, comment: 'Thông tin diện tích và giá cả rõ ràng, không mập mờ.' },
  { name: 'Lê Thị Diễm My', rating: 5, comment: 'Đã tìm được phòng studio ưng ý ở Bình Thạnh nhờ Dormi.' },
  { name: 'Phạm Hoàng Phúc', rating: 5, comment: 'Rất tiện lợi cho người bận rộn không có nhiều thời gian đi tìm trọ.' },
  { name: 'Hoàng Thị Yến', rating: 4, comment: 'Giao diện trực quan, bố cục rõ ràng, dễ tìm thông tin.' },
  { name: 'Võ Minh Trí', rating: 5, comment: 'Chức năng lọc phòng đã xác thực giúp tiết kiệm rất nhiều thời gian.' },
  { name: 'Đinh Thị Tuyết', rating: 5, comment: 'Cảm ơn Dormi, mình đã ổn định chỗ ở chỉ sau vài ngày tìm kiếm.' },
  { name: 'Bùi Văn Thắng', rating: 4, comment: 'Web hoạt động ổn định, hỗ trợ tốt trên cả máy tính lẫn điện thoại.' },
  { name: 'Tạ Thị Hương', rating: 5, comment: 'Đánh giá 5 sao cho sự minh bạch và tiện lợi của nền tảng.' },
  { name: 'Mai Quốc Việt', rating: 5, comment: 'Sẽ tiếp tục sử dụng Dormi nếu sau này có nhu cầu chuyển phòng.' },
  { name: 'Nguyễn Bảo Châu', rating: 5, comment: 'Nền tảng tìm trọ hiện đại, phù hợp với sinh viên và người đi làm trẻ.' },
];

function buildInitialReviews(): WebReview[] {
  const now = Date.now();
  const totalSpanMs = 7 * 24 * 60 * 60 * 1000;
  const stepMs = totalSpanMs / SEED_ITEMS.length;

  return SEED_ITEMS.map((item, idx) => {
    const offsetMs = Math.round(idx * stepMs + ((idx * 17) % 45) * 60 * 1000);
    return {
      id: `web-rev-${idx + 1}`,
      customerName: item.name,
      rating: item.rating,
      comment: item.comment,
      createdAt: new Date(now - offsetMs).toISOString(),
    };
  });
}

export function getWebReviews(): WebReview[] {
  try {
    const saved = localStorage.getItem(STORAGE_KEY);
    if (saved) {
      const parsed = JSON.parse(saved);
      if (Array.isArray(parsed) && parsed.length > 0) return parsed;
    }
  } catch {
    // ignore storage errors
  }
  const initial = buildInitialReviews();
  try {
    localStorage.setItem(STORAGE_KEY, JSON.stringify(initial));
  } catch {
    // ignore storage errors
  }
  return initial;
}

export function addWebReview(customerName: string, rating: number, comment: string): WebReview[] {
  const current = getWebReviews();
  const newReview: WebReview = {
    id: `web-rev-${Date.now()}`,
    customerName: customerName.trim() || 'Khách trải nghiệm',
    rating,
    comment: comment.trim(),
    createdAt: new Date().toISOString(),
  };
  const updated = [newReview, ...current];
  try {
    localStorage.setItem(STORAGE_KEY, JSON.stringify(updated));
  } catch {
    // ignore storage errors
  }
  return updated;
}

export function deleteWebReview(id: string): WebReview[] {
  const updated = getWebReviews().filter((r) => r.id !== id);
  try {
    localStorage.setItem(STORAGE_KEY, JSON.stringify(updated));
  } catch {
    // ignore storage errors
  }
  return updated;
}
