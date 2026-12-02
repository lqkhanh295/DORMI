import { useState, useMemo } from 'react';
import { Star, Search, Trash2 } from 'lucide-react';
import { Card } from '../ui/Card';
import { getWebReviews, deleteWebReview, type WebReview, type WebReviewSegment } from '../../utils/webReviews';

export default function WebReviewsAdminPanel() {
  const [reviews, setReviews] = useState<WebReview[]>(() => getWebReviews());
  const [starFilter, setStarFilter] = useState<number>(0);
  const [segmentFilter, setSegmentFilter] = useState<'All' | WebReviewSegment>('All');
  const [searchQuery, setSearchQuery] = useState('');

  const averageRating = useMemo(() => {
    if (reviews.length === 0) return '0.0';
    const sum = reviews.reduce((acc, r) => acc + r.rating, 0);
    return (sum / reviews.length).toFixed(1);
  }, [reviews]);

  const filteredReviews = useMemo(() => {
    const q = searchQuery.trim().toLowerCase();
    return reviews.filter((r) => {
      if (segmentFilter !== 'All' && (r.segment || 'Student') !== segmentFilter) return false;
      if (starFilter > 0 && r.rating !== starFilter) return false;
      if (q && !r.customerName.toLowerCase().includes(q) && !r.comment.toLowerCase().includes(q)) {
        return false;
      }
      return true;
    });
  }, [reviews, segmentFilter, starFilter, searchQuery]);

  const handleDelete = (id: string) => {
    setReviews(deleteWebReview(id));
  };

  return (
    <Card className="p-6 space-y-5">
      <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-4">
        <div>
          <div className="flex items-center gap-2.5">
            <h2 className="text-lg font-bold text-[#0F172A]">Đánh giá Website từ khách hàng</h2>
            <span className="inline-flex items-center gap-1 px-2.5 py-0.5 rounded-full bg-amber-50 border border-amber-200 text-xs font-bold text-amber-700">
              <Star className="w-3.5 h-3.5 fill-amber-400 text-amber-400" />
              {averageRating}/5 ({reviews.length})
            </span>
          </div>
          <p className="text-xs text-slate-500 mt-1">
            Chỉ quản trị viên mới xem được danh sách phản hồi này.
          </p>
        </div>

        <div className="flex flex-wrap items-center gap-2">
          <div className="relative">
            <Search className="w-4 h-4 text-slate-400 absolute left-3 top-1/2 -translate-y-1/2" />
            <input
              type="text"
              value={searchQuery}
              onChange={(e) => setSearchQuery(e.target.value)}
              placeholder="Tìm tên hoặc nội dung..."
              className="pl-9 pr-3 py-1.5 text-sm rounded-lg border border-slate-200 focus:border-[#2563EB] focus:outline-none"
            />
          </div>

          <div className="flex items-center gap-1 bg-slate-100 p-1 rounded-lg">
            {(['All', 'Student', 'Landlord'] as const).map((seg) => (
              <button
                key={seg}
                type="button"
                onClick={() => setSegmentFilter(seg)}
                className={`px-2.5 py-1 rounded-md text-xs font-semibold transition-colors cursor-pointer ${
                  segmentFilter === seg
                    ? 'bg-white text-[#0F172A] shadow-xs'
                    : 'text-slate-600 hover:text-[#0F172A]'
                }`}
              >
                {seg === 'All' ? 'Tất cả' : seg === 'Student' ? 'Sinh viên' : 'Chủ trọ'}
              </button>
            ))}
          </div>

          <div className="flex items-center gap-1 bg-slate-100 p-1 rounded-lg">
            {[0, 5, 4, 3, 2, 1].map((star) => (
              <button
                key={star}
                type="button"
                onClick={() => setStarFilter(star)}
                className={`px-2.5 py-1 rounded-md text-xs font-semibold transition-colors cursor-pointer ${
                  starFilter === star
                    ? 'bg-white text-[#0F172A] shadow-xs'
                    : 'text-slate-600 hover:text-[#0F172A]'
                }`}
              >
                {star === 0 ? 'Tất cả' : `${star}★`}
              </button>
            ))}
          </div>
        </div>
      </div>

      <div className="max-h-[460px] overflow-y-auto space-y-2.5 pr-1">
        {filteredReviews.map((rev) => (
          <div
            key={rev.id}
            className="p-3.5 rounded-xl bg-slate-50/80 border border-slate-200/80 flex items-start justify-between gap-3"
          >
            <div className="space-y-1 min-w-0">
              <div className="flex flex-wrap items-center gap-2">
                <span className="text-sm font-semibold text-[#0F172A]">{rev.customerName}</span>
                <span
                  className={`text-[10px] font-bold px-2 py-0.5 rounded-full ${
                    rev.segment === 'Landlord'
                      ? 'bg-blue-50 text-blue-700 border border-blue-200'
                      : 'bg-emerald-50 text-emerald-700 border border-emerald-200'
                  }`}
                >
                  {rev.segment === 'Landlord' ? 'Chủ trọ' : 'Sinh viên'}
                </span>
                <div className="flex items-center gap-0.5">
                  {[1, 2, 3, 4, 5].map((s) => (
                    <Star
                      key={s}
                      className={`w-3.5 h-3.5 ${
                        s <= rev.rating ? 'fill-amber-400 text-amber-400' : 'text-slate-200'
                      }`}
                    />
                  ))}
                </div>
                <span className="text-[11px] text-slate-400">
                  {new Date(rev.createdAt).toLocaleString('vi-VN', {
                    day: '2-digit',
                    month: '2-digit',
                    year: 'numeric',
                    hour: '2-digit',
                    minute: '2-digit',
                  })}
                </span>
              </div>
              {rev.criteria && (
                <div className="flex flex-wrap gap-1.5 pt-0.5">
                  <span className="text-[11px] px-2 py-0.5 rounded bg-white border border-slate-200 text-slate-600">
                    Giao diện: {rev.criteria.ui}/5
                  </span>
                  <span className="text-[11px] px-2 py-0.5 rounded bg-white border border-slate-200 text-slate-600">
                    Tìm phòng: {rev.criteria.speed}/5
                  </span>
                  <span className="text-[11px] px-2 py-0.5 rounded bg-white border border-slate-200 text-slate-600">
                    Tin cậy: {rev.criteria.trust}/5
                  </span>
                  <span className="text-[11px] px-2 py-0.5 rounded bg-white border border-slate-200 text-slate-600">
                    Hỗ trợ: {rev.criteria.support}/5
                  </span>
                </div>
              )}
              <p className="text-sm text-slate-700">
                {rev.comment ? rev.comment : <span className="italic text-slate-400">Không có nhận xét</span>}
              </p>
            </div>

            <button
              type="button"
              onClick={() => handleDelete(rev.id)}
              className="p-1.5 rounded-lg text-slate-400 hover:text-rose-600 hover:bg-rose-50 transition-colors shrink-0 cursor-pointer"
              title="Xóa đánh giá"
            >
              <Trash2 className="w-4 h-4" />
            </button>
          </div>
        ))}

        {filteredReviews.length === 0 && (
          <div className="py-8 text-center text-sm text-slate-500">
            Không có đánh giá nào phù hợp bộ lọc.
          </div>
        )}
      </div>
    </Card>
  );
}
