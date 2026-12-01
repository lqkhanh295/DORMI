import { useState, useEffect } from 'react';
import { createPortal } from 'react-dom';
import { useNavigate, useParams } from 'react-router-dom';
import { motion, AnimatePresence } from 'framer-motion';
import { Card } from '../../components/ui/Card';
import { Button } from '../../components/ui/Button';
import { useStore } from '../../store/useStore';
import { Toaster, toast } from 'sonner';
import { ArrowLeft, CheckCircle, Heart, Share2 as ShareNetwork, AlertTriangle as Warning, CalendarCheck, X, MessageSquare, ShieldCheck, Camera, Check, FileText, Flame, Users, Building2, Star } from 'lucide-react';
import { appointmentsApi, favoritesApi, reviewsApi, roomsApi, trustSafetyApi, type RoomResponse, type TrustScoreBreakdown } from '../../services/api';
import RentalApplicationModal from '../../components/transaction/RentalApplicationModal';
import TrustScoreModal from '../../components/trust/TrustScoreModal';
import ReviewModal from '../../components/room/ReviewModal';
import { modalBackdropVariants, modalContentVariants } from '../../utils/motion';
import { getOptimizedImageUrl } from '../../utils/imageUtils';

export default function RoomDetail() {
  const navigate = useNavigate();
  const { id } = useParams<{ id: string }>();
  const { currentUser } = useStore();
  
  const [roomData, setRoomData] = useState<RoomResponse | null>(null);
  const [loading, setLoading] = useState(true);
  const [notFound, setNotFound] = useState(false);
  const [showGallery, setShowGallery] = useState(false);
  const [showVerificationModal, setShowVerificationModal] = useState(false);
  const [showTrustScoreModal, setShowTrustScoreModal] = useState(false);
  const [showReviewModal, setShowReviewModal] = useState(false);
  const [reviewSummary, setReviewSummary] = useState<{
    averageRating: number;
    totalReviews: number;
    reviews: Array<{
      id: string;
      customerId: string;
      customerName: string;
      customerAvatar?: string;
      rating: number;
      comment: string;
      createdAt: string;
    }>;
  } | null>(null);
  const [trustScore, setTrustScore] = useState<TrustScoreBreakdown | null>(null);
  const [showScheduler, setShowScheduler] = useState(false);
  const [showApplicationModal, setShowApplicationModal] = useState(false);
  const [schedulerStep, setSchedulerStep] = useState<1 | 2 | 3>(1);
  const [selectedDate, setSelectedDate] = useState('');
  const [selectedTime, setSelectedTime] = useState('');
  const [isSaved, setIsSaved] = useState(false);
  const [isPulsing, setIsPulsing] = useState(false);
  const [otherLandlordRooms, setOtherLandlordRooms] = useState<any[]>([]);

  useEffect(() => {
    if (id) {
      setLoading(true);
      setNotFound(false);
      roomsApi.getRoomById(id)
        .then(res => {
          if (res && res.id) {
            setRoomData(res);
            if (res.landlordId) {
              roomsApi.getRooms({ landlordId: res.landlordId, pageSize: 6 })
                .then((rRes: any) => {
                  const list = Array.isArray(rRes) ? rRes : (rRes?.data || []);
                  setOtherLandlordRooms(list.filter((r: any) => r.id !== id));
                })
                .catch(() => {});
            }
          } else {
            setNotFound(true);
          }
        })
        .catch(() => {
          setNotFound(true);
        })
        .finally(() => {
          setLoading(false);
        });

      trustSafetyApi.getRoomTrustScore(id)
        .then(res => setTrustScore(res))
        .catch(() => {});

      reviewsApi.getRoomReviews(id)
        .then(res => setReviewSummary(res))
        .catch(() => {});

      if (currentUser) {
        favoritesApi.getFavorites()
          .then(favs => {
            if (Array.isArray(favs)) {
              setIsSaved(favs.some((f: any) => f.id === id));
            }
          })
          .catch(() => {});
      }
    } else {
      setNotFound(true);
      setLoading(false);
    }
  }, [id, currentUser]);

  useEffect(() => {
    const handleKeyDown = (e: KeyboardEvent) => {
      if (e.key === 'Escape') {
        setShowGallery(false);
        setShowVerificationModal(false);
        setShowScheduler(false);
      }
    };
    window.addEventListener('keydown', handleKeyDown);
    return () => window.removeEventListener('keydown', handleKeyDown);
  }, []);

  const photos = (roomData?.images && roomData.images.length > 0)
    ? roomData.images.map(img => img.imageUrl) 
    : [];
  const hasRealPhotos = photos.length > 0;

  const handleFavorite = async () => {
    if (!currentUser) {
      toast.error('Vui lòng đăng nhập để lưu phòng vào danh sách yêu thích!');
      return;
    }
    if (!id) return;
    const newState = !isSaved;
    setIsSaved(newState);
    if (newState) {
      setIsPulsing(true);
      setTimeout(() => setIsPulsing(false), 240);
    }
    window.dispatchEvent(new CustomEvent('favorite-toggled', {
      detail: { roomId: id, isSaved: newState, room: roomData }
    }));
    try {
      if (newState) {
        await favoritesApi.addFavorite(id);
        toast.success('Đã lưu phòng vào danh sách yêu thích!');
      } else {
        await favoritesApi.removeFavorite(id);
        toast('Đã bỏ lưu phòng.');
      }
    } catch (err: any) {
      setIsSaved(!newState);
      window.dispatchEvent(new CustomEvent('favorite-toggled', {
        detail: { roomId: id, isSaved: !newState, room: roomData }
      }));
      toast.error(err?.message || 'Không thể cập nhật danh sách yêu thích.');
    }
  };

  const handleShare = () => {
    navigator.clipboard.writeText(window.location.href);
    toast.success('Đã sao chép liên kết phòng trọ!');
  };

  const handleReport = async () => {
    if (!currentUser) {
      toast.error('Vui lòng đăng nhập để gửi báo cáo tin đăng!');
      return;
    }
    if (!id) return;
    try {
      const res = await roomsApi.reportRoom(id, {
        reason: 'Thông tin phòng không chính xác hoặc vi phạm chính sách',
        details: 'Báo cáo vi phạm từ người dùng xem phòng.'
      });
      toast.success(res?.message || 'Đã gửi báo cáo tin đăng. Ban quản trị sẽ kiểm tra trong 24h.');
    } catch (err: any) {
      toast.error(err?.message || 'Không thể gửi báo cáo vào lúc này. Vui lòng thử lại sau.');
    }
  };

  const handleConfirmSchedule = async () => {
    if (!selectedDate || !selectedTime) {
      toast.error('Vui lòng chọn ngày và giờ xem phòng!');
      return;
    }
    if (!id) return;

    try {
      await appointmentsApi.createAppointment({
        roomId: id,
        appointmentDate: `${selectedDate}T${selectedTime}:00Z`,
        notes: 'Xem phòng trực tiếp'
      });
      setSchedulerStep(3);
    } catch (err: any) {
      toast.error(err.message || 'Không thể đặt lịch xem phòng. Vui lòng chọn lại thời gian hoặc đăng nhập.');
    }
  };

  // ponytail: Apple-standard calm skeleton placeholder mirrors final layout to prevent content layout jumps
  if (loading) {
    return (
      <div className="container-dormi pt-6 pb-28 md:py-10 space-y-8 relative bg-[#F8FAFC]">
        <div className="flex justify-between items-center">
          <div className="w-28 h-10 rounded-[12px] bg-slate-200 skeleton-shimmer" />
        </div>
        
        {/* Hero Gallery Skeleton */}
        <div className="grid grid-cols-1 md:grid-cols-3 gap-6 h-[40vh] md:h-[55vh]">
          <div className="md:col-span-2 h-full bg-white shadow-clay-soft rounded-[18px] p-2 border border-[#E2E8F0]">
            <div className="w-full h-full rounded-[14px] skeleton-shimmer" />
          </div>
          <div className="hidden md:flex flex-col gap-6 h-full">
            <div className="flex-1 bg-white shadow-clay-soft rounded-[18px] p-2 border border-[#E2E8F0]">
              <div className="w-full h-full rounded-[14px] skeleton-shimmer" />
            </div>
            <div className="flex-1 bg-white shadow-clay-soft rounded-[18px] p-2 border border-[#E2E8F0]">
              <div className="w-full h-full rounded-[14px] skeleton-shimmer" />
            </div>
          </div>
        </div>

        {/* Details Skeleton */}
        <div className="grid grid-cols-1 lg:grid-cols-12 gap-10">
          <div className="lg:col-span-8 space-y-6">
            <div className="bg-white rounded-[18px] shadow-clay-soft p-8 space-y-4 border border-[#E2E8F0]">
              <div className="h-10 w-2/3 rounded-lg skeleton-shimmer" />
              <div className="h-5 w-1/3 rounded-md skeleton-shimmer" />
              <div className="h-28 w-full rounded-xl skeleton-shimmer mt-6" />
            </div>
          </div>
          <div className="lg:col-span-4 space-y-6">
            <div className="bg-white rounded-[18px] shadow-clay-soft p-6 space-y-4 border border-[#E2E8F0]">
              <div className="h-8 w-1/2 rounded-lg skeleton-shimmer" />
              <div className="h-12 w-full rounded-xl skeleton-shimmer" />
            </div>
          </div>
        </div>
      </div>
    );
  }

  if (notFound || !roomData) {
    return (
      <div className="container-dormi py-24 flex flex-col items-center justify-center min-h-[50vh] text-center space-y-6">
        <div className="w-20 h-20 bg-rose-50 text-rose-500 rounded-full flex items-center justify-center mx-auto shadow-clay-soft">
          <Warning className="w-10 h-10" />
        </div>
        <div className="space-y-2 max-w-md mx-auto">
          <h1 className="text-h2 font-bold text-[#0F172A]">Không tìm thấy phòng trọ</h1>
          <p className="text-body text-[#64748B]">
            Phòng trọ này không còn hoặc chủ trọ đã gỡ tin.
          </p>
        </div>
        <div className="flex gap-4">
          <Button variant="secondary" onClick={() => navigate(-1)}>
            <ArrowLeft className="w-4 h-4 mr-2" /> Quay lại
          </Button>
          <Button onClick={() => navigate('/search')}>
            Khám phá phòng khác
          </Button>
        </div>
      </div>
    );
  }

  return (
    <motion.div 
      initial={{ opacity: 0, y: 4 }}
      animate={{ opacity: 1, y: 0 }}
      transition={{ duration: 0.22, ease: [0.16, 1, 0.3, 1] }}
      className="container-dormi pt-6 pb-28 md:py-10 space-y-8 relative bg-[#F8FAFC]"
    >
      <Toaster position="top-center" richColors />
      
      <div className="flex justify-between items-center">
        <Button variant="secondary" className="flex items-center gap-2 touch-target" onClick={() => navigate(-1)}>
          <ArrowLeft className="w-5 h-5" /> Quay lại
        </Button>
      </div>

      {hasRealPhotos ? (
        <div className="grid grid-cols-1 md:grid-cols-3 gap-6 h-[40vh] md:h-[55vh] overflow-hidden">
          <div className="md:col-span-2 h-full min-h-0 bg-white shadow-clay-soft rounded-[18px] overflow-hidden relative group cursor-pointer p-2" onClick={() => setShowGallery(true)}>
            <div className="w-full h-full rounded-[14px] overflow-hidden">
              <img 
                src={getOptimizedImageUrl(photos[0], 1200)} 
                alt="Room Main" 
                decoding="async"
                className="w-full h-full object-cover transition-transform duration-200 group-hover:scale-[1.02]" 
              />
            </div>
            <div className="absolute inset-0 bg-[#0F172A]/20 flex items-center justify-center opacity-0 group-hover:opacity-100 transition-opacity">
              <Button variant="secondary" className="bg-white text-[#0F172A] border-none shadow-clay-soft">
                Xem tất cả ({photos.length}) ảnh
              </Button>
            </div>
          </div>
          <div className="hidden md:flex flex-col gap-6 h-full min-h-0 overflow-hidden">
            <div className="flex-1 min-h-0 overflow-hidden bg-white shadow-clay-soft rounded-[18px] p-2 cursor-pointer" onClick={() => setShowGallery(true)}>
              <img 
                src={getOptimizedImageUrl(photos[1] || photos[0], 600)} 
                alt="Room 2" 
                loading="lazy"
                decoding="async"
                className="w-full h-full object-cover rounded-[14px] transition-transform hover:scale-[1.02]" 
              />
            </div>
            <div className="flex-1 min-h-0 overflow-hidden bg-white shadow-clay-soft rounded-[18px] p-2 relative group cursor-pointer" onClick={() => setShowGallery(true)}>
              <img 
                src={getOptimizedImageUrl(photos[2] || photos[0], 600)} 
                alt="Room 3" 
                loading="lazy"
                decoding="async"
                className="w-full h-full object-cover rounded-[14px] transition-transform group-hover:scale-[1.02]" 
              />
              {photos.length > 3 && (
                <div className="absolute inset-2 rounded-[14px] bg-[#0F172A]/50 flex items-center justify-center">
                  <span className="text-white font-bold text-h2">+{photos.length - 3} Ảnh</span>
                </div>
              )}
            </div>
          </div>
        </div>
      ) : (
        <div className="w-full h-44 md:h-56 bg-white shadow-clay-soft rounded-[18px] border border-dashed border-[#CBD5E1] flex flex-col items-center justify-center p-6 text-center space-y-2">
          <Camera className="w-10 h-10 text-[#94A3B8]" />
          <h3 className="text-body font-bold text-[#475569]">Chưa có hình ảnh chụp thực tế</h3>
          <p className="text-caption text-[#64748B]">Chủ phòng chưa tải lên ảnh chụp thực tế cho phòng trọ này.</p>
        </div>
      )}

      <div className="grid grid-cols-1 lg:grid-cols-12 gap-10">
        <div className="lg:col-span-8 space-y-8">
          <div className="bg-white rounded-[18px] shadow-clay-soft p-8 space-y-6">
            <div>
              <div className="flex flex-col sm:flex-row sm:justify-between sm:items-start gap-4 mb-3">
                <h1 className="text-hero text-[#0F172A]">{roomData?.title || 'Studio Hiện Đại'}</h1>
                <div className="flex flex-wrap items-center gap-2">
                  {roomData?.isBoosted && (
                    <span className="bg-[#F2A900] text-[#00153D] text-caption font-bold px-3.5 py-1.5 rounded-full flex items-center gap-1.5 self-start shadow-sm">
                      <Flame className="w-4 h-4 fill-[#00153D] text-[#00153D]" /> Tin nổi bật
                    </span>
                  )}
                  {roomData?.isPropertyVerified && (
                    <span className="bg-[#ECFDF5] text-[#065F46] border border-[#A7F3D0] text-caption font-bold px-3.5 py-1.5 rounded-full flex items-center gap-1.5 self-start">
                      <ShieldCheck className="w-4 h-4 text-[#059669]" /> Sổ đỏ/Chủ quyền đã xác thực
                    </span>
                  )}
                  {roomData?.isVerifiedLandlord ? (
                    <button 
                      onClick={() => setShowVerificationModal(true)}
                      className="bg-[#F0FDF4] text-emerald-800 border border-emerald-200 text-xs font-semibold px-3 py-1.5 rounded-md flex items-center gap-1.5 self-start hover:bg-emerald-100/70 transition-colors"
                    >
                      <CheckCircle className="w-4 h-4 text-emerald-600" /> Chủ trọ đã xác minh CCCD
                    </button>
                  ) : (
                    <span className="bg-slate-100 text-slate-600 border border-slate-200 text-xs font-medium px-3 py-1.5 rounded-md flex items-center gap-1.5 self-start">
                      Chưa xác thực CCCD
                    </span>
                  )}
                  <button
                    onClick={() => setShowTrustScoreModal(true)}
                    className="bg-blue-50 text-blue-800 border border-blue-200 text-xs font-semibold px-3 py-1.5 rounded-md flex items-center gap-1.5 self-start hover:bg-blue-100/70 transition-colors"
                  >
                    <ShieldCheck className="w-4 h-4 text-blue-600" /> Điểm tin cậy: {trustScore?.totalScore ?? (roomData?.isVerifiedLandlord ? 85 : 70)}/100
                  </button>
                </div>
              </div>
              <p className="text-body text-[#64748B]">{roomData?.address || 'Địa chỉ phòng trọ'}</p>
            </div>

            <div className="grid grid-cols-2 sm:grid-cols-4 gap-3 pt-6 border-t border-slate-200">
              <div className="bg-slate-50 border border-slate-200/80 p-3.5 rounded-xl">
                <p className="text-slate-500 text-xs font-medium mb-1">Loại phòng</p>
                <p className="font-bold text-[#0F172A] text-body">{roomData?.roomType || 'Studio'}</p>
              </div>
              <div className="bg-slate-50 border border-slate-200/80 p-3.5 rounded-xl">
                <p className="text-slate-500 text-xs font-medium mb-1">Trạng thái</p>
                <p className="font-bold text-[#0F172A] text-body">{roomData?.status === 0 ? 'Còn trống' : 'Đã thuê'}</p>
              </div>
              <div className="bg-slate-50 border border-slate-200/80 p-3.5 rounded-xl">
                <p className="text-slate-500 text-xs font-medium mb-1">Diện tích</p>
                <p className="font-bold text-[#0F172A] text-body">{roomData?.area ? `${roomData.area} m²` : '25 m²'}</p>
              </div>
              <div className="bg-slate-50 border border-slate-200/80 p-3.5 rounded-xl">
                <p className="text-slate-500 text-xs font-medium mb-1">Số tiện ích</p>
                <p className="font-bold text-[#0F172A] text-body">
                  {roomData?.utilities ? `${roomData.utilities.split(',').filter(Boolean).length} tiện ích` : 'Đầy đủ'}
                </p>
              </div>
            </div>

            <div className="space-y-4 pt-4 border-t border-slate-200">
              <h2 className="text-h2 font-bold text-[#0F172A]">Mô tả phòng</h2>
              <p className="text-slate-600 text-body leading-relaxed whitespace-pre-line">
                {roomData?.description || 'Phòng trọ tiện nghi, thiết kế hiện đại, không gian thoáng mát.'}
              </p>
            </div>

            <div className="space-y-4 pt-6 border-t border-slate-200">
              <h2 className="text-h2 font-bold text-[#0F172A]">Tiện ích đi kèm</h2>
              <div className="flex flex-wrap gap-2">
                {(roomData?.utilities ? roomData.utilities.split(',') : ['Wifi', 'Máy lạnh', 'Tủ lạnh', 'Ban công', 'Bãi giữ xe']).map((util, i) => {
                  const name = util.trim();
                  if (!name) return null;
                  return (
                    <span key={i} className="px-3.5 py-1.5 rounded-lg bg-slate-50 text-slate-800 border border-slate-200 text-sm font-medium flex items-center gap-1.5">
                      <CheckCircle className="w-4 h-4 text-emerald-600" />
                      <span>{name}</span>
                    </span>
                  );
                })}
              </div>
            </div>

            {/* DORMI Trust Score & Safety Verification */}
            <div className="space-y-4 pt-6 border-t border-[#E2E8F0]">
              <div className="flex items-center justify-between">
                <h2 className="text-h2 font-bold text-[#0F172A] flex items-center gap-2">
                  <ShieldCheck className="w-6 h-6 text-[#2563EB]" />
                  Chỉ số tin cậy DORMI Trust Score
                </h2>
                <div className="flex items-center gap-2">
                  <span className="px-3 py-1 rounded-full text-caption font-bold bg-[#F0FDF4] text-[#16803C] border border-[#DCFCE7]">
                    {trustScore ? `${trustScore.totalScore} / 100 điểm (${trustScore.ratingLevel})` : (roomData?.isVerifiedLandlord ? '85 / 100 điểm (Rất tốt)' : '70 / 100 điểm (Tốt)')}
                  </span>
                  <button
                    onClick={() => setShowTrustScoreModal(true)}
                    className="text-caption font-semibold text-[#2563EB] hover:underline cursor-pointer"
                  >
                    Xem giải trình
                  </button>
                </div>
              </div>

              <div className="p-4 rounded-xl bg-slate-50 border border-slate-200/90 space-y-3">
                <div className="w-full bg-slate-200 h-2 rounded-full overflow-hidden">
                  <div 
                    className="h-full bg-emerald-600 rounded-full transition-[width] duration-500 ease-out" 
                    style={{ width: `${trustScore ? trustScore.totalScore : (roomData?.isVerifiedLandlord ? 85 : 70)}%` }}
                  ></div>
                </div>

                <div className="grid grid-cols-1 sm:grid-cols-2 gap-2 text-caption text-slate-600 pt-1">
                  <div className="flex items-center gap-1.5">
                    <Check className="w-4 h-4 text-emerald-600 shrink-0" />
                    <span>{roomData?.isVerifiedLandlord ? 'CCCD chủ trọ đã xác thực (+20đ)' : 'Tài khoản chủ trọ chưa KYC'}</span>
                  </div>
                  <div className="flex items-center gap-1.5">
                    <Check className={`w-4 h-4 shrink-0 ${roomData?.isPropertyVerified ? 'text-emerald-600' : 'text-slate-400'}`} />
                    <span>{roomData?.isPropertyVerified ? 'Chủ quyền phòng (Sổ đỏ) đã xác thực (+20đ)' : 'Chưa nộp hồ sơ chủ quyền phòng'}</span>
                  </div>
                  <div className="flex items-center gap-1.5">
                    <Check className="w-4 h-4 text-emerald-600 shrink-0" />
                    <span>{roomData?.images && roomData.images.length >= 3 ? 'Ảnh chụp thực tế đạt chuẩn (+15đ)' : 'Hình ảnh phòng cơ bản'}</span>
                  </div>
                  <div className="flex items-center gap-1.5">
                    <Check className="w-4 h-4 text-emerald-600 shrink-0" />
                    <span>Địa chỉ & Tọa độ phòng định vị rõ ràng (+15đ)</span>
                  </div>
                </div>
              </div>
            </div>

            {/* AI Photo Freshness & Anti-Fake Guarantee */}
            <div className="p-4 rounded-xl bg-blue-50/70 border border-blue-200/80 space-y-2">
              <div className="flex items-center justify-between">
                <div className="flex items-center gap-2 text-[#00153D] font-bold text-caption">
                  <Camera className="w-4 h-4 text-[#2563EB]" />
                  <span>Xác thực ảnh chụp thực tế & Cam kết chống ảnh ảo</span>
                </div>
                <span className="text-[11px] font-semibold text-blue-700 bg-white px-2 py-0.5 rounded-md border border-blue-200">
                  Chu kỳ: 5 - 8 tháng
                </span>
              </div>
              <p className="text-caption text-slate-600 leading-relaxed">
                DORMI áp dụng công nghệ rà soát ảnh để ngăn chặn ảnh photoshop quá đà hoặc sai lệch thực tế. Chủ phòng được khuyến cáo định kỳ cập nhật ảnh chụp mới mỗi 5 - 8 tháng để đảm bảo phòng giống 100% so với thực tế khi khách đến xem.
              </p>
            </div>

            {/* Room Reviews Section */}
            <div className="space-y-4 pt-2 border-t border-slate-200/80">
              <div className="flex flex-wrap items-center justify-between gap-3">
                <div className="flex items-center gap-3">
                  <h2 className="text-h2 font-bold text-[#0F172A]">Đánh giá từ khách thuê</h2>
                  {reviewSummary && reviewSummary.totalReviews > 0 && (
                    <span className="inline-flex items-center gap-1 px-2.5 py-1 rounded-full bg-amber-50 border border-amber-200 text-xs font-bold text-amber-700">
                      <Star className="w-3.5 h-3.5 fill-amber-400 text-amber-400" />
                      {reviewSummary.averageRating} ({reviewSummary.totalReviews})
                    </span>
                  )}
                </div>
                <Button
                  size="sm"
                  variant="outline"
                  onClick={() => {
                    if (!currentUser) {
                      toast.info('Vui lòng đăng nhập tài khoản khách thuê để đánh giá.');
                      navigate('/auth');
                      return;
                    }
                    setShowReviewModal(true);
                  }}
                >
                  <Star className="w-4 h-4 mr-1.5 text-amber-500" />
                  Viết đánh giá
                </Button>
              </div>

              {reviewSummary && reviewSummary.reviews.length > 0 ? (
                <div className="space-y-3">
                  {reviewSummary.reviews.map((rev) => (
                    <div
                      key={rev.id}
                      className="p-4 rounded-xl bg-slate-50/80 border border-slate-200/80 space-y-2"
                    >
                      <div className="flex items-center justify-between gap-2">
                        <div className="flex items-center gap-2.5">
                          <div className="w-8 h-8 rounded-full bg-[#00153D] text-white flex items-center justify-center text-xs font-bold shrink-0">
                            {rev.customerName?.charAt(0)?.toUpperCase() || 'K'}
                          </div>
                          <div>
                            <p className="text-sm font-semibold text-[#0F172A]">{rev.customerName}</p>
                            <p className="text-[11px] text-slate-400">
                              {new Date(rev.createdAt).toLocaleString('vi-VN', {
                                day: '2-digit',
                                month: '2-digit',
                                year: 'numeric',
                                hour: '2-digit',
                                minute: '2-digit',
                              })}
                            </p>
                          </div>
                        </div>
                        <div className="flex items-center gap-0.5">
                          {[1, 2, 3, 4, 5].map((s) => (
                            <Star
                              key={s}
                              className={`w-3.5 h-3.5 ${
                                s <= rev.rating ? 'fill-amber-400 text-amber-400' : 'text-slate-300'
                              }`}
                            />
                          ))}
                        </div>
                      </div>
                      <p className="text-sm text-slate-700 leading-relaxed">{rev.comment}</p>
                    </div>
                  ))}
                </div>
              ) : (
                <div className="p-6 rounded-xl bg-slate-50 border border-dashed border-slate-200 text-center text-sm text-slate-500">
                  Chưa có đánh giá nào cho phòng trọ này. Hãy là người đầu tiên chia sẻ trải nghiệm!
                </div>
              )}
            </div>
          </div>
        </div>

        <div className="lg:col-span-4 flex flex-col">
          <Card className="p-6 bg-white border border-slate-200/90 shadow-md rounded-2xl lg:sticky lg:top-20 space-y-6">
            <div>
              <p className="text-[32px] font-bold text-[#00153D] leading-none mb-1.5">
                {roomData ? `${Number(roomData.price).toLocaleString('vi-VN')}đ` : '0đ'} <span className="text-caption text-slate-500 font-normal">/ tháng</span>
              </p>
              <p className="text-caption text-slate-500 font-medium">Giá thuê niêm yết của chủ trọ</p>
            </div>

            {/* Deposit & Move-in Budget Preview */}
            <div className="p-3.5 bg-slate-50 rounded-xl border border-slate-200/90 space-y-2 text-xs">
              <div className="flex items-center justify-between text-slate-700">
                <span className="flex items-center gap-1.5 font-medium">
                  <ShieldCheck className="w-3.5 h-3.5 text-blue-700" />
                  Tiền cọc bảo đảm:
                </span>
                <span className="font-bold text-[#00153D]">
                  {roomData ? `${Number(roomData.price).toLocaleString('vi-VN')}đ` : '0đ'}
                  <span className="text-[11px] font-normal text-slate-500 ml-1">(1 tháng)</span>
                </span>
              </div>
              <div className="flex items-center justify-between pt-1.5 border-t border-slate-200 text-slate-900 font-semibold">
                <span>Dự kiến chi phí dọn vào:</span>
                <span className="text-[#00153D] font-bold text-sm">
                  {roomData ? `${(Number(roomData.price) * 2).toLocaleString('vi-VN')}đ` : '0đ'}
                </span>
              </div>
              <p className="text-[10px] text-slate-500 italic">
                (Gồm: 1 tháng tiền phòng + 1 tháng tiền cọc được hoàn lại khi hết hạn hợp đồng)
              </p>
            </div>

            <div className="space-y-3">
              {roomData?.status === 1 ? (
                <div className="p-3.5 bg-rose-50 border border-rose-200 rounded-xl text-center space-y-1">
                  <p className="text-caption font-bold text-rose-700">Căn phòng này đã được thuê</p>
                  <p className="text-[11px] text-rose-600">Hiện tại chủ nhà không nhận thêm lịch xem hay hồ sơ thuê mới.</p>
                </div>
              ) : (
                <>
                  <Button 
                    variant="primary" 
                    fullWidth 
                    size="lg" 
                    onClick={() => {
                      if (!currentUser) navigate('/auth');
                      else setShowApplicationModal(true);
                    }}
                    className="flex items-center justify-center gap-2 shadow-clay-primary text-white"
                  >
                    <FileText className="w-5 h-5 text-white" />
                    <span>Nộp hồ sơ thuê ngay</span>
                  </Button>

                  <Button 
                    variant="outline" 
                    fullWidth 
                    size="md" 
                    onClick={() => {
                      if (!currentUser) navigate('/auth');
                      else {
                        setSchedulerStep(1);
                        setShowScheduler(true);
                      }
                    }}
                    className="flex items-center justify-center gap-2 border-[#CBD5E1] text-[#00153D]"
                  >
                    <CalendarCheck className="w-4 h-4 text-[#00153D]" />
                    Đặt lịch xem phòng
                  </Button>
                </>
              )}

              <Button 
                variant="outline" 
                fullWidth 
                size="md" 
                onClick={() => {
                  if (!currentUser) navigate('/auth');
                  else navigate('/tenant/post', {
                    state: {
                      roomId: roomData.id,
                      roomTitle: roomData.title,
                      roomAddress: roomData.address,
                      roomPrice: roomData.price
                    }
                  });
                }}
                className="flex items-center justify-center gap-2 border-[#CBD5E1] text-[#00153D]"
              >
                <Users className="w-4 h-4 text-[#00153D]" />
                Tìm bạn ở ghép phòng này
              </Button>

              <Button 
                variant="secondary" 
                fullWidth 
                size="md" 
                onClick={handleFavorite}
                className="flex items-center justify-center gap-2"
              >
                <Heart className={`w-5 h-5 text-[#C62828] ${isSaved ? 'fill-current' : ''} ${isPulsing ? 'favorite-heart-pulse' : ''}`} />
                {isSaved ? 'Đã lưu phòng' : 'Lưu phòng'}
              </Button>
            </div>

            <div className="flex items-center justify-between pt-4 border-t border-[#E2E8F0] text-caption font-semibold">
              <button 
                onClick={handleShare} 
                className="text-[#64748B] hover:text-[#00153D] flex items-center gap-1.5 touch-target min-h-0 min-w-0"
              >
                <ShareNetwork className="w-4 h-4" /> Chia sẻ
              </button>

              <button 
                onClick={handleReport} 
                className="text-[#64748B] hover:text-[#C62828] flex items-center gap-1.5 touch-target min-h-0 min-w-0"
              >
                <Warning className="w-4 h-4 text-[#C62828]" /> Báo cáo tin
              </button>
            </div>

            <div className="pt-4 border-t border-[#E2E8F0] space-y-4">
              <div className="flex items-center gap-3">
                <div className="w-12 h-12 bg-[#00153D] text-white rounded-full flex items-center justify-center font-bold text-h3">
                  {(roomData?.landlordName || 'L')[0]}
                </div>
                <div>
                  <p className="font-bold text-[#0F172A] text-body">{roomData?.landlordName || 'Chủ nhà'}</p>
                  {roomData?.landlordPhone && <p className="text-caption text-[#64748B]">SĐT: {roomData.landlordPhone}</p>}
                </div>
              </div>

              <Button
                variant="secondary"
                fullWidth
                size="md"
                onClick={() => {
                  if (!currentUser) {
                    navigate('/auth');
                    return;
                  }
                  const chatRoute = currentUser.role === 'Landlord' ? '/landlord/chat' : '/tenant/chat';
                  navigate(chatRoute, {
                    state: {
                      targetUserId: roomData?.landlordId,
                      targetUserName: roomData?.landlordName,
                      targetUserRole: 'Landlord'
                    }
                  });
                }}
                className="flex items-center justify-center gap-2"
              >
                <MessageSquare className="w-4 h-4 text-[#00153D]" />
                Nhắn tin với chủ trọ
              </Button>

              {roomData?.landlordId && (
                <Button
                  variant="secondary"
                  fullWidth
                  size="md"
                  onClick={() => {
                    navigate(`/search?landlordId=${roomData.landlordId}&landlordName=${encodeURIComponent(roomData.landlordName || 'Chủ trọ')}`);
                  }}
                  className="flex items-center justify-center gap-2 border border-slate-200 text-[#00153D] hover:bg-slate-50"
                >
                  <Building2 className="w-4 h-4 text-blue-600" />
                  <span>Xem tất cả phòng của chủ trọ này</span>
                </Button>
              )}
            </div>
          </Card>
        </div>

      </div>

      {/* Mobile Sticky Bottom Action Bar */}
      {roomData && (
        <div className="md:hidden fixed bottom-0 left-0 right-0 z-40 bg-white/95 backdrop-blur-md border-t border-slate-200 p-3 shadow-lg flex items-center justify-between gap-3">
          <div className="flex flex-col shrink-0">
            <span className="text-[11px] text-slate-500 font-medium">Giá thuê phòng</span>
            <span className="text-base font-bold text-[#00153D]">
              {Number(roomData.price).toLocaleString('vi-VN')}₫<span className="text-[11px] font-normal text-slate-500">/th</span>
            </span>
          </div>

          <div className="flex items-center gap-2 flex-1 justify-end">
            {roomData.status === 1 ? (
              <span className="px-3 py-2 bg-rose-50 text-rose-700 border border-rose-200 text-xs font-bold rounded-xl">
                Đã có người thuê
              </span>
            ) : (
              <>
                <button
                  type="button"
                  onClick={() => {
                    if (!currentUser) navigate('/auth');
                    else {
                      setSchedulerStep(1);
                      setShowScheduler(true);
                    }
                  }}
                  className="px-3 py-2.5 bg-slate-100 hover:bg-slate-200 text-[#00153D] text-xs font-bold rounded-xl transition-colors flex items-center gap-1.5 touch-target shrink-0"
                >
                  <CalendarCheck className="w-4 h-4 text-[#00153D]" />
                  <span>Hẹn xem</span>
                </button>

                <button
                  type="button"
                  onClick={() => {
                    if (!currentUser) navigate('/auth');
                    else setShowApplicationModal(true);
                  }}
                  className="px-3.5 py-2.5 bg-[#00153D] hover:bg-[#073372] text-white text-xs font-bold rounded-xl transition-colors flex items-center gap-1.5 shadow-xs touch-target"
                >
                  <FileText className="w-4 h-4 text-white" />
                  <span>Nộp hồ sơ ngay</span>
                </button>
              </>
            )}
          </div>
        </div>
      )}

      {/* Other Rooms by Same Landlord Section */}
      {otherLandlordRooms.length > 0 && (
        <div className="mt-12 pt-8 border-t border-[#E2E8F0] space-y-4">
          <div className="flex items-center justify-between">
            <div>
              <h2 className="text-xl font-bold text-[#0F172A] flex items-center gap-2">
                <Building2 className="w-5 h-5 text-blue-600" />
                <span>Các phòng khác của chủ trọ này</span>
              </h2>
              <p className="text-xs text-[#64748B] mt-0.5">Khám phá thêm các lựa chọn phòng trọ uy tín từ cùng chủ nhà.</p>
            </div>
            <button
              onClick={() => navigate(`/search?landlordId=${roomData?.landlordId}&landlordName=${encodeURIComponent(roomData?.landlordName || 'Chủ trọ')}`)}
              className="text-xs font-bold text-blue-600 hover:text-blue-800 transition-colors"
            >
              Xem tất cả ({otherLandlordRooms.length + 1}) →
            </button>
          </div>

          <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-5">
            {otherLandlordRooms.slice(0, 3).map((r: any) => (
              <Card 
                key={r.id} 
                className="overflow-hidden bg-white rounded-2xl border border-slate-200/90 shadow-xs hover:shadow-md transition-shadow cursor-pointer flex flex-col"
                onClick={() => navigate(`/room/${r.id}`)}
              >
                <div className="h-44 bg-slate-100 overflow-hidden relative">
                  <img
                    src={r.images?.[0]?.imageUrl || 'https://images.unsplash.com/photo-1522708323590-d24dbb6b0267?auto=format&fit=crop&w=400&q=80'}
                    alt={r.title}
                    className="w-full h-full object-cover hover:scale-105 transition-transform duration-300"
                  />
                  <div className="absolute top-2.5 right-2.5 bg-slate-900/80 backdrop-blur-xs text-white text-[11px] font-bold px-2.5 py-1 rounded-lg">
                    {Number(r.price).toLocaleString('vi-VN')}₫/tháng
                  </div>
                </div>
                <div className="p-4 flex-1 flex flex-col justify-between space-y-2">
                  <h3 className="font-bold text-sm text-slate-900 line-clamp-1">{r.title}</h3>
                  <p className="text-xs text-slate-500 line-clamp-1">{r.address}</p>
                  <div className="pt-2 border-t border-slate-100 flex items-center justify-between text-xs text-slate-600">
                    <span>{r.area}m²</span>
                    <span className="text-blue-600 font-semibold">Xem chi tiết →</span>
                  </div>
                </div>
              </Card>
            ))}
          </div>
        </div>
      )}

      {/* Gallery Modal */}
      {createPortal(
        <AnimatePresence>
          {showGallery && (
            <motion.div 
              variants={modalBackdropVariants}
              initial="hidden"
              animate="visible"
              exit="exit"
              role="dialog"
              aria-modal="true"
              className="fixed inset-0 z-[100] bg-[#0F172A]/90 backdrop-blur-md flex flex-col p-6 overflow-y-auto"
            >
              <div className="flex justify-between items-center mb-6 max-w-5xl mx-auto w-full">
                <h3 className="text-h2 font-bold text-white">Hình ảnh căn hộ ({photos.length})</h3>
                <button 
                  onClick={() => setShowGallery(false)} 
                  className="text-white hover:text-[#EEF2F6] p-2 rounded-full hover:bg-white/10 transition-colors"
                  aria-label="Đóng thư viện ảnh"
                >
                  <X className="w-6 h-6" />
                </button>
              </div>
              <motion.div 
                variants={modalContentVariants}
                initial="hidden"
                animate="visible"
                exit="exit"
                className="grid grid-cols-1 md:grid-cols-2 gap-4 max-w-5xl mx-auto w-full motion-gpu my-auto"
              >
                {photos.map((photo, i) => (
                  <img 
                    key={i} 
                    src={getOptimizedImageUrl(photo, 800)} 
                    alt={`Photo ${i}`} 
                    loading="lazy" 
                    decoding="async" 
                    className="w-full h-64 object-cover rounded-xl shadow-lg border border-white/10" 
                  />
                ))}
              </motion.div>
            </motion.div>
          )}
        </AnimatePresence>,
        document.body
      )}

      {/* Verification Details Modal */}
      {createPortal(
        <AnimatePresence>
          {showVerificationModal && (
            <div className="fixed inset-0 z-[100] flex items-center justify-center bg-[#0F172A]/60 backdrop-blur-xs p-4 overflow-y-auto">
              <motion.div 
                variants={modalBackdropVariants}
                initial="hidden"
                animate="visible"
                exit="exit"
                onClick={() => setShowVerificationModal(false)}
                className="fixed inset-0"
              />
              <motion.div 
                variants={modalContentVariants}
                initial="hidden"
                animate="visible"
                exit="exit"
                role="dialog"
                aria-modal="true"
                className="relative my-auto bg-white rounded-2xl shadow-xl max-w-md w-full p-6 space-y-6 overflow-hidden border border-[#E2E8F0]"
              >
                <div className="flex justify-between items-center border-b border-[#E2E8F0] pb-4">
                  <div className="flex items-center gap-2 text-[#16803C]">
                    <CheckCircle className="w-6 h-6" />
                    <h3 className="text-h3 font-bold text-[#0F172A]">Thông tin đã xác minh</h3>
                  </div>
                  <button 
                    onClick={() => setShowVerificationModal(false)} 
                    className="text-[#64748B] hover:text-[#0F172A] p-1 rounded-full hover:bg-slate-100 transition-colors"
                    aria-label="Đóng"
                  >
                    <X className="w-5 h-5" />
                  </button>
                </div>

                <div className="space-y-3 text-body text-[#0F172A]">
                  <div className="flex items-center gap-3 p-3 bg-[#F8FAFC] rounded-xl border border-[#E2E8F0]">
                    <CheckCircle className="w-5 h-5 text-[#16803C]" />
                    <span>Chủ trọ đã xác minh CCCD</span>
                  </div>
                  <div className="flex items-center gap-3 p-3 bg-[#F8FAFC] rounded-xl border border-[#E2E8F0]">
                    <CheckCircle className="w-5 h-5 text-[#16803C]" />
                    <span>Hình ảnh phòng trọ chụp thực tế</span>
                  </div>
                </div>

                <div className="text-caption text-[#64748B] border-t border-[#E2E8F0] pt-4 text-center">
                  Lần duyệt tin gần nhất: <span className="font-semibold text-[#0F172A]">12/08/2026</span>
                </div>
              </motion.div>
            </div>
          )}
        </AnimatePresence>,
        document.body
      )}

      {/* Scheduler Modal */}
      {createPortal(
        <AnimatePresence>
          {showScheduler && (
            <div className="fixed inset-0 z-[100] flex items-center justify-center bg-[#0F172A]/60 backdrop-blur-xs p-4 overflow-y-auto">
              <motion.div 
                variants={modalBackdropVariants}
                initial="hidden"
                animate="visible"
                exit="exit"
                onClick={() => setShowScheduler(false)}
                className="fixed inset-0"
              />
              <motion.div 
                variants={modalContentVariants}
                initial="hidden"
                animate="visible"
                exit="exit"
                role="dialog"
                aria-modal="true"
                className="relative my-auto bg-white rounded-2xl shadow-xl max-w-md w-full p-6 space-y-6 overflow-hidden border border-[#E2E8F0]"
              >
                <div className="flex justify-between items-center border-b border-[#E2E8F0] pb-4">
                <h3 className="text-h3 font-bold text-[#0F172A] flex items-center gap-2">
                  {schedulerStep === 3 ? (
                    <>
                      <Check className="w-5 h-5 text-emerald-600" />
                      <span>Đã đặt lịch xem phòng</span>
                    </>
                  ) : (
                    <span>Đặt lịch xem phòng</span>
                  )}
                </h3>
                <button 
                  onClick={() => setShowScheduler(false)} 
                  className="text-[#64748B] hover:text-[#0F172A] p-1 rounded-full hover:bg-slate-100 transition-colors"
                  aria-label="Đóng"
                >
                  <X className="w-5 h-5" />
                </button>
              </div>

              {schedulerStep !== 3 && (
                <div className="space-y-6">
                  <div>
                    <label className="block text-caption font-semibold text-[#64748B] uppercase mb-2">1. Chọn ngày xem phòng</label>
                    <input 
                      type="date" 
                      min={new Date().toISOString().split('T')[0]}
                      value={selectedDate}
                      onChange={e => { setSelectedDate(e.target.value); setSchedulerStep(2); }}
                      className="w-full bg-[#F8FAFC] shadow-clay-inset border border-[#E2E8F0] rounded-[12px] px-4 py-2.5 text-body text-[#0F172A] outline-none min-h-[44px]"
                    />
                  </div>

                  {schedulerStep >= 2 && (
                    <div className="space-y-2">
                      <label className="block text-caption font-semibold text-[#64748B] uppercase mb-2">2. Chọn khung giờ</label>
                      <div className="grid grid-cols-2 gap-2">
                        {['09:00', '10:30', '14:00', '16:00'].map(slot => (
                          <button
                            key={slot}
                            type="button"
                            onClick={() => setSelectedTime(slot)}
                            className={`py-2.5 rounded-[12px] text-caption font-semibold transition-[background-color,color,border-color] duration-150 active:scale-95 ${selectedTime === slot ? 'btn-clay-primary text-white border-[#00153D]' : 'bg-[#F8FAFC] border border-[#E2E8F0] text-[#0F172A]'}`}
                          >
                            {slot}
                          </button>
                        ))}
                      </div>
                    </div>
                  )}

                  <Button fullWidth size="lg" onClick={handleConfirmSchedule}>
                    Xác nhận lịch xem phòng
                  </Button>
                </div>
              )}

              {schedulerStep === 3 && (
                <div className="space-y-6 text-center py-4">
                  <div className="w-16 h-16 bg-[#F0FDF4] text-[#16803C] rounded-full flex items-center justify-center mx-auto shadow-xs">
                    <CalendarCheck className="w-8 h-8" />
                  </div>
                  <div className="space-y-2">
                    <h4 className="text-h3 font-bold text-[#0F172A]">Đã gửi lịch xem phòng!</h4>
                    <div className="bg-[#F8FAFC] shadow-clay-inset p-4 rounded-[12px] text-body font-semibold text-[#00153D] space-y-1">
                      <p>Ngày: {selectedDate}</p>
                      <p>Giờ dự kiến: {selectedTime}</p>
                    </div>
                    <p className="text-caption text-[#64748B]">
                      Chủ trọ sẽ xác nhận lịch hẹn qua tin nhắn sớm nhất.
                    </p>
                  </div>
                  <Button 
                    fullWidth 
                    onClick={() => {
                      const chatRoute = currentUser?.role === 'Landlord' ? '/landlord/chat' : '/tenant/chat';
                      navigate(chatRoute, { 
                        state: { 
                          tab: 'appointments',
                          targetUserId: roomData?.landlordId,
                          targetUserName: roomData?.landlordName,
                          targetUserRole: 'Landlord'
                        } 
                      });
                    }}
                  >
                    Xem lịch & Nhắn tin với chủ trọ
                  </Button>
                </div>
              )}
            </motion.div>
          </div>
        )}
        </AnimatePresence>,
        document.body
      )}

      {/* Rental Application Modal */}
      {roomData && (
        <RentalApplicationModal
          isOpen={showApplicationModal}
          onClose={() => setShowApplicationModal(false)}
          roomId={roomData.id}
          roomTitle={roomData.title}
          roomPrice={roomData.price}
          landlordName={roomData.landlordName || 'Chủ nhà'}
        />
      )}

      {/* Trust Score Breakdown Modal */}
      {roomData && (
        <TrustScoreModal
          isOpen={showTrustScoreModal}
          onClose={() => setShowTrustScoreModal(false)}
          roomId={roomData.id}
          roomTitle={roomData.title}
        />
      )}

      {/* Review Popup Modal */}
      {roomData && (
        <ReviewModal
          isOpen={showReviewModal}
          onClose={() => setShowReviewModal(false)}
          roomId={roomData.id}
          roomTitle={roomData.title}
          onSuccess={() => {
            if (id) {
              reviewsApi.getRoomReviews(id)
                .then(res => setReviewSummary(res))
                .catch(() => {});
            }
          }}
        />
      )}
    </motion.div>
  );
}
