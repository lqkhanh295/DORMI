import { useState, useEffect } from 'react';
import { createPortal } from 'react-dom';
import { motion, AnimatePresence } from 'framer-motion';
import { Star, MessageSquarePlus, X } from 'lucide-react';
import { toast } from 'sonner';
import { useStore } from '../../store/useStore';
import { Button } from '../ui/Button';
import { modalBackdropVariants, modalContentVariants } from '../../utils/motion';
import { addWebReview } from '../../utils/webReviews';

const RATING_LABELS: Record<number, string> = {
  1: 'Rất tệ',
  2: 'Chưa hài lòng',
  3: 'Bình thường',
  4: 'Hài lòng',
  5: 'Tuyệt vời',
};

export default function WebReviewsSection() {
  const { currentUser } = useStore();
  const [isModalOpen, setIsModalOpen] = useState(false);
  const [rating, setRating] = useState(5);
  const [hoverRating, setHoverRating] = useState(0);
  const [name, setName] = useState(currentUser?.fullName || '');
  const [comment, setComment] = useState('');

  useEffect(() => {
    if (currentUser?.fullName && !name) {
      setName(currentUser.fullName);
    }
  }, [currentUser?.fullName, name]);

  const activeRating = hoverRating || rating;

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    const trimmedComment = comment.trim();
    if (!trimmedComment) {
      toast.error('Vui lòng nhập nhận xét của bạn về website.');
      return;
    }

    addWebReview(name, rating, trimmedComment);
    toast.success('Cảm ơn bạn đã gửi đánh giá! Quản trị viên đã ghi nhận phản hồi của bạn.');
    setComment('');
    setRating(5);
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
                      Chia sẻ cảm nhận của bạn để chúng tôi cải thiện tốt hơn.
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
                  <div className="flex flex-col items-center py-3 px-4 rounded-xl bg-slate-50 border border-slate-100">
                    <div className="flex items-center gap-2">
                      {[1, 2, 3, 4, 5].map((star) => (
                        <button
                          key={star}
                          type="button"
                          onClick={() => setRating(star)}
                          onMouseEnter={() => setHoverRating(star)}
                          onMouseLeave={() => setHoverRating(0)}
                          className="p-1 transition-transform hover:scale-110 cursor-pointer"
                          aria-label={`${star} sao`}
                        >
                          <Star
                            className={`w-7 h-7 transition-colors ${
                              star <= activeRating
                                ? 'fill-amber-400 text-amber-400'
                                : 'text-slate-300'
                            }`}
                          />
                        </button>
                      ))}
                    </div>
                    <span className="text-xs font-semibold text-amber-600 mt-2">
                      {RATING_LABELS[activeRating]} ({activeRating}/5)
                    </span>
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
                      Nhận xét của bạn
                    </label>
                    <textarea
                      rows={4}
                      value={comment}
                      onChange={(e) => setComment(e.target.value)}
                      placeholder="Bạn thấy trải nghiệm tìm phòng trên Dormi thế nào?"
                      className="w-full rounded-xl border border-slate-200 px-3.5 py-2.5 text-sm text-slate-800 placeholder:text-slate-400 focus:border-[#2563EB] focus:outline-none focus:ring-2 focus:ring-[#2563EB]/15 resize-none"
                      maxLength={500}
                    />
                  </div>

                  <div className="flex items-center justify-end gap-2.5 pt-2">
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
