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

const STORAGE_KEY = 'dormi_web_reviews_v3';

const SEED_ITEMS: Array<{
  name: string;
  criteria: WebReviewCriteria;
  comment: string;
}> = [
  { name: 'An Nguyễn Trần Cẩm', criteria: { ui: 5, speed: 5, trust: 5, support: 4 }, comment: 'ok' },
  { name: 'Trần Quốc Di', criteria: { ui: 5, speed: 4, trust: 5, support: 5 }, comment: 'ổn áp' },
  { name: 'Phạm Anh Kiệt', criteria: { ui: 4, speed: 4, trust: 4, support: 4 }, comment: '' },
  { name: 'Đặng Anh Thư', criteria: { ui: 5, speed: 5, trust: 4, support: 5 }, comment: 'nhanh gọn' },
  { name: 'Phạm Phúc Bảo', criteria: { ui: 5, speed: 5, trust: 5, support: 5 }, comment: 'tốt' },
  { name: 'Quang Anh', criteria: { ui: 4, speed: 5, trust: 4, support: 4 }, comment: 'tìm phòng lẹ' },
  { name: 'Nguyễn Đỗ Minh Châu', criteria: { ui: 5, speed: 5, trust: 5, support: 4 }, comment: '' },
  { name: 'Châu Hoàng Chí Tôn', criteria: { ui: 5, speed: 4, trust: 5, support: 5 }, comment: 'ngon' },
  { name: 'Bùi Hải Dương', criteria: { ui: 4, speed: 4, trust: 5, support: 4 }, comment: 'dễ dùng' },
  { name: 'Dương Tuấn An', criteria: { ui: 5, speed: 5, trust: 4, support: 5 }, comment: 'được' },
  { name: 'Duong Vu', criteria: { ui: 5, speed: 5, trust: 5, support: 5 }, comment: '' },
  { name: 'Vũ Duy Nguyên', criteria: { ui: 4, speed: 4, trust: 4, support: 4 }, comment: 'xài ổn' },
  { name: 'Trác Kiến Phú', criteria: { ui: 5, speed: 4, trust: 5, support: 5 }, comment: 'okela' },
  { name: 'Nguyễn Lê Thu Hằng', criteria: { ui: 3, speed: 3, trust: 4, support: 3 }, comment: 'tạm' },
  { name: 'Nguyễn Nhật Gia Hân', criteria: { ui: 5, speed: 5, trust: 5, support: 5 }, comment: '' },
  { name: 'Degreyz Harris', criteria: { ui: 5, speed: 5, trust: 4, support: 5 }, comment: 'tiện' },
  { name: 'Trần Hiếu Thảo', criteria: { ui: 4, speed: 4, trust: 4, support: 4 }, comment: 'ổn' },
  { name: 'Hải', criteria: { ui: 5, speed: 5, trust: 5, support: 4 }, comment: '' },
  { name: 'Hoàng Thị Quỳnh Lan', criteria: { ui: 5, speed: 5, trust: 5, support: 5 }, comment: 'duyệt' },
  { name: 'Hồ Tuyên Danh', criteria: { ui: 4, speed: 5, trust: 4, support: 4 }, comment: 'lọc nhanh' },
  { name: 'Trần Huyền Ngân', criteria: { ui: 5, speed: 4, trust: 5, support: 5 }, comment: '' },
  { name: 'Thẩm Thanh Huy', criteria: { ui: 5, speed: 5, trust: 5, support: 4 }, comment: 'mượt' },
  { name: 'Hoàng Lam', criteria: { ui: 4, speed: 4, trust: 4, support: 4 }, comment: 'cũng được' },
  { name: 'Nguyễn Huỳnh Tấn Đạt', criteria: { ui: 5, speed: 5, trust: 5, support: 5 }, comment: 'chất lượng' },
  { name: 'Nguyễn Đào Khả Minh', criteria: { ui: 5, speed: 4, trust: 5, support: 5 }, comment: '' },
  { name: 'Hoàng Thị Khánh Linh', criteria: { ui: 4, speed: 4, trust: 4, support: 3 }, comment: 'tạm ổn' },
  { name: 'Mai Võ Khiêm', criteria: { ui: 5, speed: 5, trust: 5, support: 5 }, comment: 'ưng' },
  { name: 'Khôi Tô', criteria: { ui: 5, speed: 5, trust: 4, support: 5 }, comment: '' },
  { name: 'Anh Kiệt', criteria: { ui: 4, speed: 4, trust: 5, support: 4 }, comment: 'đẹp' },
  { name: 'Phan Nguyễn Anh Thy', criteria: { ui: 5, speed: 5, trust: 5, support: 4 }, comment: 'ok nha' },
  { name: 'Ngô Minh Khôi', criteria: { ui: 5, speed: 4, trust: 5, support: 5 }, comment: '' },
  { name: 'Lê Thành Đạt', criteria: { ui: 4, speed: 4, trust: 4, support: 4 }, comment: 'xài được' },
  { name: 'xuannhi', criteria: { ui: 5, speed: 5, trust: 5, support: 5 }, comment: 'tốt' },
  { name: 'Lê Nguyễn Hoàng Anh', criteria: { ui: 5, speed: 5, trust: 4, support: 5 }, comment: '' },
  { name: 'Nguyen Thanh Long', criteria: { ui: 4, speed: 4, trust: 4, support: 4 }, comment: 'ổn' },
  { name: 'Nguyễn Hoàng Long', criteria: { ui: 5, speed: 5, trust: 5, support: 5 }, comment: 'nhanh' },
  { name: 'Lê Quốc Khánh', criteria: { ui: 5, speed: 4, trust: 5, support: 5 }, comment: '' },
  { name: 'Phan Nguyễn Ly Na', criteria: { ui: 3, speed: 3, trust: 3, support: 4 }, comment: 'hơi ít phòng' },
  { name: 'Lê Nhật Minh', criteria: { ui: 5, speed: 5, trust: 5, support: 4 }, comment: 'tiện lợi' },
  { name: 'Nguyễn Lê Nguyệt Minh', criteria: { ui: 5, speed: 5, trust: 4, support: 5 }, comment: '' },
  { name: 'Trần Ngọc Thảo My', criteria: { ui: 4, speed: 4, trust: 4, support: 4 }, comment: 'rõ ràng' },
  { name: 'Nguyen Anh Tai', criteria: { ui: 5, speed: 5, trust: 5, support: 5 }, comment: 'ok' },
  { name: 'Nguyễn Thị Diệp', criteria: { ui: 5, speed: 4, trust: 5, support: 5 }, comment: '' },
  { name: 'Nguyễn Năng Đăng Khoa', criteria: { ui: 4, speed: 4, trust: 4, support: 4 }, comment: 'dễ nhìn' },
  { name: 'Nguyễn Mỹ Ngọc', criteria: { ui: 5, speed: 5, trust: 5, support: 5 }, comment: 'chuẩn' },
  { name: 'Nguyễn Đức Khải', criteria: { ui: 5, speed: 5, trust: 4, support: 5 }, comment: '' },
  { name: 'Nguyễn Hoàng Bảo Trân', criteria: { ui: 4, speed: 4, trust: 4, support: 4 }, comment: 'ổn định' },
  { name: 'Nguyễn Minh Tiệp', criteria: { ui: 5, speed: 5, trust: 5, support: 5 }, comment: '5 sao' },
  { name: 'Nguyễn Phước Thanh Tâm', criteria: { ui: 5, speed: 4, trust: 5, support: 4 }, comment: '' },
  { name: 'Quỳnh Như', criteria: { ui: 5, speed: 5, trust: 5, support: 5 }, comment: 'hay' },
  { name: 'Thái Duy', criteria: { ui: 5, speed: 4, trust: 5, support: 5 }, comment: 'okela' },
  { name: 'Nguyễn Xuân Sỹ', criteria: { ui: 4, speed: 5, trust: 4, support: 4 }, comment: '' },
  { name: 'Hoang Nhat Minh', criteria: { ui: 5, speed: 5, trust: 5, support: 4 }, comment: 'gọn' },
  { name: 'DevinHoang', criteria: { ui: 5, speed: 4, trust: 4, support: 5 }, comment: 'tốt' },
  { name: 'Nguyễn Quang Thanh', criteria: { ui: 4, speed: 4, trust: 5, support: 4 }, comment: '' },
  { name: 'Nguyễn Thanh Trí', criteria: { ui: 5, speed: 5, trust: 5, support: 5 }, comment: 'rất ổn' },
  { name: 'Phạm Bá Nhật Quang', criteria: { ui: 5, speed: 5, trust: 4, support: 5 }, comment: 'ok' },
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
