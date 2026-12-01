export interface WebReviewCriteria {
  ui: number;       // Giao diện & Dễ dùng
  speed: number;    // Tốc độ & Tìm phòng
  trust: number;    // Độ tin cậy thông tin
  support: number;  // Hỗ trợ & Phản hồi
}

export interface WebReview {
  id: string;
  customerName: string;
  rating: number;
  criteria: WebReviewCriteria;
  comment: string;
  createdAt: string;
}

const STORAGE_KEY = 'dormi_web_reviews_v2';

const SEED_ITEMS: Array<{
  name: string;
  criteria: WebReviewCriteria;
  comment: string;
}> = [
  { name: 'Nguyễn Minh Anh', criteria: { ui: 5, speed: 5, trust: 5, support: 4 }, comment: 'ok' },
  { name: 'Trần Quốc Bảo', criteria: { ui: 5, speed: 4, trust: 5, support: 5 }, comment: 'ổn áp' },
  { name: 'Lê Thảo Vy', criteria: { ui: 4, speed: 4, trust: 4, support: 4 }, comment: '' },
  { name: 'Phạm Đức Huy', criteria: { ui: 5, speed: 5, trust: 4, support: 5 }, comment: 'nhanh gọn' },
  { name: 'Võ Ngọc Hân', criteria: { ui: 5, speed: 5, trust: 5, support: 5 }, comment: 'tốt' },
  { name: 'Đặng Hoàng Nam', criteria: { ui: 4, speed: 5, trust: 4, support: 4 }, comment: 'tìm phòng lẹ' },
  { name: 'Bùi Thị Lan', criteria: { ui: 5, speed: 5, trust: 5, support: 4 }, comment: '' },
  { name: 'Huỳnh Tấn Phát', criteria: { ui: 5, speed: 4, trust: 5, support: 5 }, comment: 'ngon' },
  { name: 'Ngô Khánh Linh', criteria: { ui: 4, speed: 4, trust: 5, support: 4 }, comment: 'dễ dùng' },
  { name: 'Dương Văn Khoa', criteria: { ui: 5, speed: 5, trust: 4, support: 5 }, comment: 'được' },
  { name: 'Trương Mỹ Duyên', criteria: { ui: 5, speed: 5, trust: 5, support: 5 }, comment: '' },
  { name: 'Lý Gia Hưng', criteria: { ui: 4, speed: 4, trust: 4, support: 4 }, comment: 'xài ổn' },
  { name: 'Phan Thanh Trúc', criteria: { ui: 5, speed: 4, trust: 5, support: 5 }, comment: 'okela' },
  { name: 'Vũ Đình Trọng', criteria: { ui: 3, speed: 3, trust: 4, support: 3 }, comment: 'tạm' },
  { name: 'Đỗ Phương Thảo', criteria: { ui: 5, speed: 5, trust: 5, support: 5 }, comment: '' },
  { name: 'Nguyễn Hữu Phước', criteria: { ui: 5, speed: 5, trust: 4, support: 5 }, comment: 'tiện' },
  { name: 'Trần Bảo Ngọc', criteria: { ui: 4, speed: 4, trust: 4, support: 4 }, comment: 'ổn' },
  { name: 'Lê Văn Tài', criteria: { ui: 5, speed: 5, trust: 5, support: 4 }, comment: '' },
  { name: 'Phạm Quỳnh Như', criteria: { ui: 5, speed: 5, trust: 5, support: 5 }, comment: 'duyệt' },
  { name: 'Hoàng Gia Bảo', criteria: { ui: 4, speed: 5, trust: 4, support: 4 }, comment: 'lọc nhanh' },
  { name: 'Võ Thị Thu Hà', criteria: { ui: 5, speed: 4, trust: 5, support: 5 }, comment: '' },
  { name: 'Đinh Công Minh', criteria: { ui: 5, speed: 5, trust: 5, support: 4 }, comment: 'mượt' },
  { name: 'Bùi Ngọc Ánh', criteria: { ui: 4, speed: 4, trust: 4, support: 4 }, comment: 'cũng được' },
  { name: 'Tạ Quang Khải', criteria: { ui: 5, speed: 5, trust: 5, support: 5 }, comment: 'chất lượng' },
  { name: 'Mai Thị Hồng', criteria: { ui: 5, speed: 4, trust: 5, support: 5 }, comment: '' },
  { name: 'Nguyễn Tiến Dũng', criteria: { ui: 4, speed: 4, trust: 4, support: 3 }, comment: 'tạm ổn' },
  { name: 'Trần Thu Trang', criteria: { ui: 5, speed: 5, trust: 5, support: 5 }, comment: 'ưng' },
  { name: 'Lê Hoàng Long', criteria: { ui: 5, speed: 5, trust: 4, support: 5 }, comment: '' },
  { name: 'Phạm Minh Thư', criteria: { ui: 4, speed: 4, trust: 5, support: 4 }, comment: 'đẹp' },
  { name: 'Võ Văn Kiệt', criteria: { ui: 5, speed: 5, trust: 5, support: 4 }, comment: 'ok nha' },
  { name: 'Đặng Thị Kim Oanh', criteria: { ui: 5, speed: 4, trust: 5, support: 5 }, comment: '' },
  { name: 'Huỳnh Đức Thịnh', criteria: { ui: 4, speed: 4, trust: 4, support: 4 }, comment: 'xài được' },
  { name: 'Ngô Thanh Vân', criteria: { ui: 5, speed: 5, trust: 5, support: 5 }, comment: 'tốt' },
  { name: 'Dương Quốc Trung', criteria: { ui: 5, speed: 5, trust: 4, support: 5 }, comment: '' },
  { name: 'Trương Thị Bích', criteria: { ui: 4, speed: 4, trust: 4, support: 4 }, comment: 'ổn' },
  { name: 'Lý Minh Quân', criteria: { ui: 5, speed: 5, trust: 5, support: 5 }, comment: 'nhanh' },
  { name: 'Phan Ngọc Mai', criteria: { ui: 5, speed: 4, trust: 5, support: 5 }, comment: '' },
  { name: 'Vũ Hải Đăng', criteria: { ui: 3, speed: 3, trust: 3, support: 4 }, comment: 'hơi ít phòng' },
  { name: 'Đỗ Thị Cẩm Tú', criteria: { ui: 5, speed: 5, trust: 5, support: 4 }, comment: 'tiện lợi' },
  { name: 'Nguyễn Nhật Hào', criteria: { ui: 5, speed: 5, trust: 4, support: 5 }, comment: '' },
  { name: 'Trần Anh Tuấn', criteria: { ui: 4, speed: 4, trust: 4, support: 4 }, comment: 'rõ ràng' },
  { name: 'Lê Thị Diễm My', criteria: { ui: 5, speed: 5, trust: 5, support: 5 }, comment: 'ok' },
  { name: 'Phạm Hoàng Phúc', criteria: { ui: 5, speed: 4, trust: 5, support: 5 }, comment: '' },
  { name: 'Hoàng Thị Yến', criteria: { ui: 4, speed: 4, trust: 4, support: 4 }, comment: 'dễ nhìn' },
  { name: 'Võ Minh Trí', criteria: { ui: 5, speed: 5, trust: 5, support: 5 }, comment: 'chuẩn' },
  { name: 'Đinh Thị Tuyết', criteria: { ui: 5, speed: 5, trust: 4, support: 5 }, comment: '' },
  { name: 'Bùi Văn Thắng', criteria: { ui: 4, speed: 4, trust: 4, support: 4 }, comment: 'ổn định' },
  { name: 'Tạ Thị Hương', criteria: { ui: 5, speed: 5, trust: 5, support: 5 }, comment: '5 sao' },
  { name: 'Mai Quốc Việt', criteria: { ui: 5, speed: 4, trust: 5, support: 4 }, comment: '' },
  { name: 'Nguyễn Bảo Châu', criteria: { ui: 5, speed: 5, trust: 5, support: 5 }, comment: 'hay' },
];

function avgRating(c: WebReviewCriteria): number {
  return Math.round((c.ui + c.speed + c.trust + c.support) / 4);
}

function buildInitialReviews(): WebReview[] {
  const now = Date.now();
  const totalSpanMs = 7 * 24 * 60 * 60 * 1000;
  const stepMs = totalSpanMs / SEED_ITEMS.length;

  return SEED_ITEMS.map((item, idx) => {
    const offsetMs = Math.round(idx * stepMs + ((idx * 17) % 45) * 60 * 1000);
    return {
      id: `web-rev-${idx + 1}`,
      customerName: item.name,
      rating: avgRating(item.criteria),
      criteria: item.criteria,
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

export function addWebReview(
  customerName: string,
  criteria: WebReviewCriteria,
  comment: string
): WebReview[] {
  const current = getWebReviews();
  const newReview: WebReview = {
    id: `web-rev-${Date.now()}`,
    customerName: customerName.trim() || 'Khách trải nghiệm',
    rating: avgRating(criteria),
    criteria,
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
