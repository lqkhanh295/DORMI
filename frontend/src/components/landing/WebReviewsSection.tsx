import { useState, useEffect } from 'react';
import { createPortal } from 'react-dom';
import { motion, AnimatePresence } from 'framer-motion';
import { Star, MessageSquarePlus, X } from 'lucide-react';
import { toast } from 'sonner';
import { useStore } from '../../store/useStore';
import { Button } from '../ui/Button';
import { modalBackdropVariants, modalContentVariants } from '../../utils/motion';
import { addWebReview, type WebReviewCriteria } from '../../utils/webReviews';

const CRITERIA_LIST: Array<{ key: keyof WebReviewCriteria; label: string }> = [
  { key: 'ui', label: 'Giao diện & Dễ dùng' },
  { key: 'speed', label: 'Tốc độ & Tìm phòng' },
  { key: 'trust', label: 'Độ tin cậy thông tin' },
  { key: 'support', label: 'Hỗ trợ & Phản hồi' },
];

export default function WebReviewsSection() {
  const { currentUser } = useStore();
  const [isModalOpen, setIsModalOpen] = useState(false);
  const [criteria, setCriteria] = useState<WebReviewCriteria>({
    ui: 5,
    speed: 5,
    trust: 5,
    support: 5,
  });
  const [name, setName] = useState(currentUser?.name || '');
  const [comment, setComment] = useState('');

  useEffect(() => {
    if (currentUser?.name && !name) {
      setName(currentUser.name);
    }
  }, [currentUser?.name, name]);

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    addWebReview(name, criteria, comment);
    toast.success('Cảm ơn bạn đã gửi đánh giá! Quản trị viên đã ghi nhận phản hồi của bạn.');
    setComment('');
    setCriteria({ ui: 5, speed: 5, trust: 5, support: 5 });
    setIsModalOpen(false);
  };

  return (
    <section className="py-12 bg-slate-50/70 border-t border-slate-200/70">
      <div className="max-w-7xl mx-auto px-4 sm:px-6 lg:px-8">
        <div className="rounded-2xl bg-white border border-slate-200/80 p-6 sm:p-8 shadow-xs flex flex-col sm:flex-row sm:items-center justify-between gap-4">
          <div>
            <h2 className="text-xl sm:text-2xl font-bold text-[#0F172A]">
              Bạn thấy trải nghiệm trên Dormi thế nào?
            </h2>
            <p className="text-sm text-slate-600 mt-1">
              Mọi góp ý của bạn sẽ được gửi trực tiếp đến đội ngũ quản trị để cải thiện nền tảng tốt hơn.
            </p>
          </div>

          <Button onClick={() => setIsModalOpen(true)} className="shrink-0">
            <MessageSquarePlus className="w-4 h-4 mr-2" />
            Đánh giá web
          </Button>
        </div>
      </div>

      {createPortal(
        <AnimatePresence>
          {isModalOpen && (
            <div className="fixed inset-0 z-50 flex items-center justify-center p-4">
              <motion.div
                variants={modalBackdropVariants}
                initial="hidden"
                animate="visible"
                exit="exit"
                onClick={() => setIsModalOpen(false)}
                className="fixed inset-0 bg-slate-900/50 backdrop-blur-xs"
              />

              <motion.div
                variants={modalContentVariants}
                initial="hidden"
                animate="visible"
                exit="exit"
                className="relative z-10 w-full max-w-md rounded-2xl bg-white p-6 shadow-2xl border border-slate-100"
              >
                <div className="flex items-start justify-between gap-3 mb-4">
                  <div>
                    <h3 className="text-lg font-bold text-[#0F172A]">Đánh giá website Dormi</h3>
                    <p className="text-xs text-slate-500 mt-0.5">
                      Chấm điểm theo từng tiêu chí bên dưới.
                    </p>
                  </div>
                  <button
                    type="button"
                    onClick={() => setIsModalOpen(false)}
                    className="p-1.5 rounded-lg text-slate-400 hover:text-slate-600 hover:bg-slate-100 transition-colors cursor-pointer"
                    aria-label="Đóng"
                  >
                    <X className="w-5 h-5" />
                  </button>
                </div>

                <form onSubmit={handleSubmit} className="space-y-4">
                  <div className="space-y-2.5 p-3.5 rounded-xl bg-slate-50 border border-slate-100">
                    {CRITERIA_LIST.map(({ key, label }) => (
                      <div key={key} className="flex items-center justify-between gap-2">
                        <span className="text-xs font-semibold text-slate-700">{label}</span>
                        <div className="flex items-center gap-1">
                          {[1, 2, 3, 4, 5].map((star) => (
                            <button
                              key={star}
                              type="button"
                              onClick={() => setCriteria((prev) => ({ ...prev, [key]: star }))}
                              className="p-0.5 transition-transform hover:scale-110 cursor-pointer"
                              aria-label={`${label} ${star} sao`}
                            >
                              <Star
                                className={`w-5 h-5 transition-colors ${
                                  star <= criteria[key]
                                    ? 'fill-amber-400 text-amber-400'
                                    : 'text-slate-300'
                                }`}
                              />
                            </button>
                          ))}
                        </div>
                      </div>
                    ))}
                  </div>

                  <div>
                    <label className="block text-xs font-semibold text-slate-700 mb-1.5">
                      Tên hiển thị
                    </label>
                    <input
                      type="text"
                      value={name}
                      onChange={(e) => setName(e.target.value)}
                      placeholder="Nhập tên của bạn"
                      className="w-full rounded-xl border border-slate-200 px-3.5 py-2 text-sm text-slate-800 placeholder:text-slate-400 focus:border-[#2563EB] focus:outline-none focus:ring-2 focus:ring-[#2563EB]/15"
                      maxLength={60}
                    />
                  </div>

                  <div>
                    <label className="block text-xs font-semibold text-slate-700 mb-1.5">
                      Nhận xét thêm (không bắt buộc)
                    </label>
                    <textarea
                      rows={3}
                      value={comment}
                      onChange={(e) => setComment(e.target.value)}
                      placeholder="Có thể bỏ trống..."
                      className="w-full rounded-xl border border-slate-200 px-3.5 py-2 text-sm text-slate-800 placeholder:text-slate-400 focus:border-[#2563EB] focus:outline-none focus:ring-2 focus:ring-[#2563EB]/15 resize-none"
                      maxLength={500}
                    />
                  </div>

                  <div className="flex items-center justify-end gap-2.5 pt-1">
                    <Button type="button" variant="outline" onClick={() => setIsModalOpen(false)}>
                      Hủy
                    </Button>
                    <Button type="submit">Gửi đánh giá</Button>
                  </div>
                </form>
              </motion.div>
            </div>
          )}
        </AnimatePresence>,
        document.body
      )}
    </section>
  );
}
