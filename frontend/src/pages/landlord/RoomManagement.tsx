import { useState, useEffect, useRef } from 'react';
import { createPortal } from 'react-dom';
import { useNavigate } from 'react-router-dom';
import { Card } from '../../components/ui/Card';
import { Button } from '../../components/ui/Button';
import { roomsApi, imagesApi, landlordApi, leasesApi, type RoomResponse } from '../../services/api';
import { toast } from 'sonner';
import { Pencil, Eye, EyeOff, Trash2, CheckCircle2, Clock, XCircle, Image as ImageIcon, Check, X, Plus, Camera, Flame, Heart, AlertTriangle, FileText } from 'lucide-react';
import { motion, AnimatePresence } from 'framer-motion';
import { modalBackdropVariants, modalContentVariants } from '../../utils/motion';
import { PageMotion } from '../../components/common/Motion';
import { useStore } from '../../store/useStore';

const UTILITY_OPTIONS = [
  'Wifi', 'Máy lạnh', 'Tủ lạnh', 'Máy giặt', 'Ban công', 
  'Giờ giấc tự do', 'Thang máy', 'Bãi giữ xe', 'Nội thất đầy đủ', 
  'Bảo vệ 24/7', 'Bếp riêng', 'Không chung chủ'
];

export default function RoomManagement() {
  const navigate = useNavigate();
  const currentUser = useStore(state => state.currentUser);
  const isAdmin = currentUser?.role === 'Admin';
  const [myRooms, setMyRooms] = useState<RoomResponse[]>([]);
  const [loading, setLoading] = useState(true);
  const [editingRoom, setEditingRoom] = useState<RoomResponse | null>(null);
  const [isAdding, setIsAdding] = useState(false);
  const [uploadingImage, setUploadingImage] = useState(false);
  // ponytail: track in-flight Cloudinary uploads so we await them before submit
  const pendingUploads = useRef<Promise<void>[]>([]);
  const uploadedUrlsMap = useRef<Map<string, string>>(new Map());
  
  const [customUtilityInput, setCustomUtilityInput] = useState('');
  const [customUtilityEditInput, setCustomUtilityEditInput] = useState('');

  const [newRoom, setNewRoom] = useState({
    title: '',
    price: 0,
    address: '',
    roomType: 'Studio',
    description: '',
    area: 25,
    utilities: ['Wifi', 'Máy lạnh'],
    virtual3DUrl: '',
    imageUrls: [] as string[]
  });

  // ponytail: active plan listing quota
  const [planInfo, setPlanInfo] = useState<{ currentPlan: string; roomsUsed: number; maxRoomLimit: number }>({
    currentPlan: 'Free',
    roomsUsed: 0,
    maxRoomLimit: 2
  });
  const [roomLeaseMap, setRoomLeaseMap] = useState<Record<string, { status: string; id: string }>>({});
  const [roomStatsMap, setRoomStatsMap] = useState<Record<string, { views: number; saves: number }>>({});

  const loadRooms = async () => {
    try {
      setLoading(true);
      const [roomsRes, analyticsRes, leasesRes, leadAnalyticsRes] = await Promise.allSettled([
        roomsApi.getRooms({ page: 1, pageSize: 50, landlordOnly: true }),
        landlordApi.getAnalytics(true),
        leasesApi.getMyLeases(),
        landlordApi.getLeadAnalytics(true)
      ]);

      let loadedRooms: RoomResponse[] = [];
      if (roomsRes.status === 'fulfilled' && roomsRes.value?.data) {
        loadedRooms = roomsRes.value.data;
        setMyRooms(loadedRooms);
      }

      if (leadAnalyticsRes.status === 'fulfilled' && Array.isArray(leadAnalyticsRes.value?.topRooms)) {
        const statsMap: Record<string, { views: number; saves: number }> = {};
        leadAnalyticsRes.value.topRooms.forEach((r: any) => {
          if (r.roomId) {
            statsMap[r.roomId] = {
              views: Number(r.views ?? 0),
              saves: Number(r.saves ?? 0)
            };
          }
        });
        setRoomStatsMap(statsMap);
      }

      if (leasesRes.status === 'fulfilled' && Array.isArray(leasesRes.value)) {
        const map: Record<string, { status: string; id: string }> = {};
        leasesRes.value.forEach((l: any) => {
          if (l.roomId && (l.status === 'PendingSignature' || l.status === 'Active')) {
            map[l.roomId] = { status: l.status, id: l.id };
          }
        });
        setRoomLeaseMap(map);
      }

      const activeRoomsCount = loadedRooms.filter(r => Number(r.status) !== 3).length;
      if (analyticsRes.status === 'fulfilled' && analyticsRes.value) {
        setPlanInfo({
          currentPlan: analyticsRes.value.currentPlan || 'Free',
          roomsUsed: analyticsRes.value.roomsUsed ?? activeRoomsCount,
          maxRoomLimit: analyticsRes.value.maxRoomLimit ?? 2
        });
      } else {
        setPlanInfo(prev => ({
          ...prev,
          roomsUsed: activeRoomsCount
        }));
      }
    } catch (err) {
      console.warn('Failed to load rooms or plan info from API:', err);
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    loadRooms();

    const handleRoomStatusUpdate = () => {
      loadRooms();
    };

    const handleKeyDown = (e: KeyboardEvent) => {
      if (e.key === 'Escape') {
        setIsAdding(false);
        setEditingRoom(null);
      }
    };

    window.addEventListener('room-status-updated', handleRoomStatusUpdate);
    window.addEventListener('room-status-changed', handleRoomStatusUpdate);
    window.addEventListener('keydown', handleKeyDown);

    return () => {
      window.removeEventListener('room-status-updated', handleRoomStatusUpdate);
      window.removeEventListener('room-status-changed', handleRoomStatusUpdate);
      window.removeEventListener('keydown', handleKeyDown);
    };
  }, []);

  const compressImage = (file: File): Promise<string> => {
    return new Promise((resolve) => {
      const img = new Image();
      const url = URL.createObjectURL(file);
      img.onload = () => {
        const canvas = document.createElement('canvas');
        const MAX_WIDTH = 800;
        const MAX_HEIGHT = 800;
        let width = img.width;
        let height = img.height;

        if (width > height) {
          if (width > MAX_WIDTH) {
            height *= MAX_WIDTH / width;
            width = MAX_WIDTH;
          }
        } else {
          if (height > MAX_HEIGHT) {
            width *= MAX_HEIGHT / height;
            height = MAX_HEIGHT;
          }
        }

        canvas.width = width;
        canvas.height = height;
        const ctx = canvas.getContext('2d');
        if (ctx) {
          ctx.fillStyle = '#FFFFFF';
          ctx.fillRect(0, 0, width, height);
          ctx.drawImage(img, 0, 0, width, height);
        }

        const dataUrl = canvas.toDataURL('image/jpeg', 0.82);
        URL.revokeObjectURL(url);
        resolve(dataUrl);
      };
      img.onerror = () => {
        URL.revokeObjectURL(url);
        resolve('https://images.unsplash.com/photo-1522708323590-d24dbb6b0267?auto=format&fit=crop&w=800&q=80');
      };
      img.src = url;
    });
  };

  const handleImageUpload = async (e: React.ChangeEvent<HTMLInputElement>, isEdit: boolean = false) => {
    const files = Array.from(e.target.files || []);
    if (files.length === 0) return;

    setUploadingImage(true);

    try {
      for (const file of files) {
        // 1. Instant 800px Canvas Compression (0.02s) -> Fast 50KB JPEG Data URL
        const compressedUrl = await compressImage(file);

        if (isEdit) {
          setEditingRoom(prev => prev ? {
            ...prev,
            images: [
              ...(prev.images || []),
              { id: GuidRandom(), imageUrl: compressedUrl, isPrimary: (prev.images?.length || 0) === 0 }
            ]
          } : null);
        } else {
          setNewRoom(prev => ({
            ...prev,
            imageUrls: [...prev.imageUrls, compressedUrl]
          }));
        }

        // 2. Async Cloudinary sync in background — tracked so submit can await
        const uploadPromise = imagesApi.uploadImage(file).then(res => {
          if (res?.imageUrl) {
            uploadedUrlsMap.current.set(compressedUrl, res.imageUrl);
            if (isEdit) {
              setEditingRoom(prev => prev ? {
                ...prev,
                images: prev.images.map(img => img.imageUrl === compressedUrl ? { ...img, imageUrl: res.imageUrl } : img)
              } : null);
            } else {
              setNewRoom(prev => ({
                ...prev,
                imageUrls: prev.imageUrls.map(url => url === compressedUrl ? res.imageUrl : url)
              }));
            }
          }
        }).catch(() => {
          // If upload fails, fallback to clean remote URL, never keep raw base64
          const safeFallback = 'https://images.unsplash.com/photo-1522708323590-d24dbb6b0267?auto=format&fit=crop&w=800&q=80';
          uploadedUrlsMap.current.set(compressedUrl, safeFallback);
          if (isEdit) {
            setEditingRoom(prev => prev ? {
              ...prev,
              images: prev.images.map(img => img.imageUrl === compressedUrl ? { ...img, imageUrl: safeFallback } : img)
            } : null);
          } else {
            setNewRoom(prev => ({
              ...prev,
              imageUrls: prev.imageUrls.map(url => url === compressedUrl ? safeFallback : url)
            }));
          }
        });
        pendingUploads.current.push(uploadPromise);
      }

      toast.success(`Đã nạp và tối ưu ${files.length} ảnh phòng trọ!`);
    } catch (err) {
      toast.error('Không thể đọc file ảnh.');
    } finally {
      setUploadingImage(false);
      e.target.value = '';
    }
  };

  const GuidRandom = () => Math.random().toString(36).substring(2, 9);

  const toggleUtility = (utility: string, isEdit: boolean = false) => {
    if (isEdit && editingRoom) {
      const currentUtils = editingRoom.utilities ? editingRoom.utilities.split(',').map(u => u.trim()) : [];
      const updated = currentUtils.includes(utility)
        ? currentUtils.filter(u => u !== utility)
        : [...currentUtils, utility];
      setEditingRoom({ ...editingRoom, utilities: updated.join(', ') });
    } else {
      setNewRoom(prev => {
        const exists = prev.utilities.includes(utility);
        return {
          ...prev,
          utilities: exists ? prev.utilities.filter(u => u !== utility) : [...prev.utilities, utility]
        };
      });
    }
  };

  const handleAddCustomUtility = (isEdit: boolean = false) => {
    if (isEdit && editingRoom) {
      const trimmed = customUtilityEditInput.trim();
      if (!trimmed) return;
      const currentUtils = editingRoom.utilities ? editingRoom.utilities.split(',').map(u => u.trim()) : [];
      if (!currentUtils.includes(trimmed)) {
        setEditingRoom({
          ...editingRoom,
          utilities: [...currentUtils, trimmed].join(', ')
        });
      }
      setCustomUtilityEditInput('');
    } else {
      const trimmed = customUtilityInput.trim();
      if (!trimmed) return;
      if (!newRoom.utilities.includes(trimmed)) {
        setNewRoom(prev => ({
          ...prev,
          utilities: [...prev.utilities, trimmed]
        }));
      }
      setCustomUtilityInput('');
    }
  };

  const handleDeleteRoom = async (roomId: string) => {
    if (!window.confirm('Bạn có chắc chắn muốn xóa bài đăng phòng trọ này không? Hành động này không thể hoàn tác.')) return;
    try {
      await roomsApi.deleteRoom(roomId);
      toast.success('Đã xóa phòng trọ!');
      loadRooms();
    } catch {
      toast.error('Không thể xóa phòng trọ.');
    }
  };

  const handleToggleHideRoom = async (room: RoomResponse) => {
    const isCurrentlyHidden = Number(room.status) === 3;
    const newStatus = isCurrentlyHidden ? 0 : 3;
    try {
      await roomsApi.updateRoomStatus(room.id, newStatus);
      toast.success(newStatus === 3 ? 'Đã ẩn phòng trọ khỏi trang công khai (Home/Search)!' : 'Đã hiển thị phòng trọ trở lại!');
      loadRooms();
    } catch (err: any) {
      toast.error(err?.message || 'Thao tác ẩn/hiện tin không thành công.');
    }
  };

  const handleSaveEdit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!editingRoom) return;
    try {
      // Wait for any in-flight Cloudinary uploads to finish
      if (pendingUploads.current.length > 0) {
        toast.info('Đang chờ tải ảnh lên...');
        await Promise.all(pendingUploads.current);
        pendingUploads.current = [];
      }

      await roomsApi.updateRoom(editingRoom.id, {
        title: editingRoom.title,
        description: editingRoom.description || 'Mô tả phòng trọ',
        price: editingRoom.price,
        area: editingRoom.area || 25,
        utilities: editingRoom.utilities || 'Wifi',
        roomType: editingRoom.roomType || 'Studio',
        address: editingRoom.address || 'Chưa cập nhật địa chỉ',
        virtual3DUrl: editingRoom.virtual3DUrl,
        status: Number(editingRoom.status),
        imageUrls: editingRoom.images 
          ? editingRoom.images.map(img => {
              const resolved = uploadedUrlsMap.current.get(img.imageUrl) ?? img.imageUrl;
              return resolved.startsWith('data:')
                ? 'https://images.unsplash.com/photo-1522708323590-d24dbb6b0267?auto=format&fit=crop&w=800&q=80'
                : resolved;
            })
          : []
      });
      toast.success('Đã lưu thay đổi thông tin phòng!');
      setEditingRoom(null);
      loadRooms();
    } catch {
      toast.error('Không thể lưu thay đổi.');
    }
  };

  const handleAddNew = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!newRoom.title.trim()) {
      toast.error('Vui lòng nhập tiêu đề bài đăng.');
      return;
    }
    if (!newRoom.address.trim()) {
      toast.error('Vui lòng nhập địa chỉ chi tiết.');
      return;
    }

    try {
      // Wait for any in-flight Cloudinary uploads to finish
      if (pendingUploads.current.length > 0) {
        toast.info('Đang chờ tải ảnh lên...');
        await Promise.all(pendingUploads.current);
        pendingUploads.current = [];
      }

      const cleanImages = newRoom.imageUrls.map(url => {
        const resolved = uploadedUrlsMap.current.get(url) ?? url;
        return resolved.startsWith('data:')
          ? 'https://images.unsplash.com/photo-1522708323590-d24dbb6b0267?auto=format&fit=crop&w=800&q=80'
          : resolved;
      });
      const finalImages = cleanImages.length > 0 
        ? cleanImages 
        : ['https://images.unsplash.com/photo-1522708323590-d24dbb6b0267?auto=format&fit=crop&w=800&q=80'];

      await roomsApi.createRoom({
        title: newRoom.title,
        price: Number(newRoom.price),
        address: newRoom.address,
        roomType: newRoom.roomType,
        description: newRoom.description || 'Phòng trọ tiện nghi, không gian thoáng mát.',
        area: Number(newRoom.area) || 25,
        utilities: newRoom.utilities.join(', '),
        virtual3DUrl: newRoom.virtual3DUrl,
        imageUrls: finalImages
      });
      toast.success('Đã đăng phòng trọ mới!');
      setIsAdding(false);
      setNewRoom({
        title: '',
        price: 0,
        address: '',
        roomType: 'Studio',
        description: '',
        area: 25,
        utilities: ['Wifi', 'Máy lạnh'],
        virtual3DUrl: '',
        imageUrls: []
      });
      loadRooms();
    } catch (err: any) {
      toast.error(err?.message || 'Không thể tạo bài đăng phòng trọ mới.');
    }
  };

  const removeImage = (index: number, isEdit: boolean = false) => {
    if (isEdit && editingRoom) {
      const updated = [...editingRoom.images];
      updated.splice(index, 1);
      setEditingRoom({ ...editingRoom, images: updated });
    } else {
      setNewRoom(prev => ({
        ...prev,
        imageUrls: prev.imageUrls.filter((_, i) => i !== index)
      }));
    }
  };

  return (
    <PageMotion className="space-y-6 relative bg-[#F8FAFC]">
      <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-4">
        <div>
          <h1 className="text-2xl font-black text-[#00153D]">Quản lý phòng trọ</h1>
          <p className="text-body text-[#64748B]">Theo dõi danh sách phòng, trạng thái duyệt và quản lý gói đẩy tin.</p>
        </div>
        <div className="flex items-center gap-3">
          <div className={`text-xs px-3.5 py-1.5 rounded-xl border shadow-xs flex items-center gap-2 ${
            !isAdmin && planInfo.roomsUsed >= planInfo.maxRoomLimit && planInfo.maxRoomLimit < 999
              ? 'bg-amber-50/90 border-amber-300 text-amber-900'
              : 'bg-white border-slate-200 text-slate-700'
          }`}>
            <span className={`w-2 h-2 rounded-full ${
              isAdmin
                ? 'bg-amber-500'
                : (!isAdmin && planInfo.roomsUsed >= planInfo.maxRoomLimit && planInfo.maxRoomLimit < 999
                  ? 'bg-amber-500 animate-pulse'
                  : (planInfo.currentPlan.toLowerCase().includes('pro') 
                    ? 'bg-blue-600' 
                    : (planInfo.currentPlan.toLowerCase().includes('business') ? 'bg-purple-600' : 'bg-emerald-600')))
            }`} />
            <span className="font-bold">
              {isAdmin
                ? `Toàn quyền Admin: Không giới hạn (${myRooms.length} phòng)`
                : (planInfo.currentPlan.toLowerCase().includes('business') 
                  ? `Gói Doanh Nghiệp (${planInfo.roomsUsed} phòng)` 
                  : `${planInfo.currentPlan.toLowerCase().includes('pro') ? 'Gói Pro' : 'Gói Miễn Phí'}: ${planInfo.roomsUsed}/${planInfo.maxRoomLimit} phòng${!isAdmin && planInfo.roomsUsed >= planInfo.maxRoomLimit && planInfo.maxRoomLimit < 999 ? ' (Hết hạn mức)' : ''}`)}
            </span>
            {!isAdmin && planInfo.roomsUsed >= planInfo.maxRoomLimit && planInfo.maxRoomLimit < 999 && (
              <button 
                type="button" 
                onClick={() => navigate('/landlord/pricing')}
                className="text-amber-800 hover:text-amber-900 font-bold underline ml-1 cursor-pointer"
              >
                Nâng cấp
              </button>
            )}
          </div>
          <Button 
            onClick={() => {
              if (!isAdmin && planInfo.roomsUsed >= planInfo.maxRoomLimit && planInfo.maxRoomLimit < 999) {
                toast.error(
                  `Bạn đang có ${planInfo.roomsUsed}/${planInfo.maxRoomLimit} phòng (đạt giới hạn của ${planInfo.currentPlan.toLowerCase().includes('pro') ? 'Gói Pro' : 'Gói Miễn Phí'}). Vui lòng nâng cấp gói để đăng thêm phòng!`,
                  {
                    action: {
                      label: 'Nâng cấp ngay',
                      onClick: () => navigate('/landlord/pricing')
                    }
                  }
                );
                return;
              }
              setIsAdding(true);
            }}
          >
            + Thêm phòng mới
          </Button>
        </div>
      </div>

      {!isAdmin && planInfo.roomsUsed >= planInfo.maxRoomLimit && planInfo.maxRoomLimit < 999 && (
        <div className="bg-amber-50/90 border border-amber-200 rounded-2xl p-4 flex flex-col sm:flex-row sm:items-center justify-between gap-3 text-amber-900 shadow-xs">
          <div className="flex items-start sm:items-center gap-3">
            <div className="w-8 h-8 rounded-xl bg-amber-500 text-white flex items-center justify-center shrink-0">
              <AlertTriangle className="w-4 h-4" />
            </div>
            <div>
              <p className="text-xs font-bold">
                {planInfo.roomsUsed > planInfo.maxRoomLimit
                  ? `Tài khoản đang có ${planInfo.roomsUsed} phòng (vượt quá hạn mức ${planInfo.maxRoomLimit} phòng của Gói ${planInfo.currentPlan.toLowerCase().includes('pro') ? 'Pro' : 'Miễn Phí'}).`
                  : `Bạn đã sử dụng hết hạn mức ${planInfo.maxRoomLimit}/${planInfo.maxRoomLimit} phòng của Gói ${planInfo.currentPlan.toLowerCase().includes('pro') ? 'Pro' : 'Miễn Phí'}.`}
              </p>
              <p className="text-[11px] text-amber-700 mt-0.5">
                Các phòng hiện tại vẫn được quản lý bình thường. Để đăng thêm phòng mới, vui lòng nâng cấp gói hội viên.
              </p>
            </div>
          </div>
          <Button 
            variant="primary" 
            onClick={() => navigate('/landlord/pricing')}
            className="shrink-0 text-xs px-3.5 py-1.5 bg-blue-600 hover:bg-blue-700 text-white font-bold"
          >
            Nâng cấp Gói dịch vụ
          </Button>
        </div>
      )}

      <div className="grid grid-cols-1 gap-6">
        {loading ? (
          <div className="space-y-4">
            {[1, 2, 3].map(i => (
              <div key={i} className="flex flex-col md:flex-row p-4 gap-6 items-center bg-white rounded-2xl border border-slate-200 shadow-xs">
                <div className="w-full h-48 md:w-48 md:h-32 rounded-xl skeleton-shimmer shrink-0" />
                <div className="flex-1 space-y-3 w-full">
                  <div className="h-6 w-1/2 rounded-md skeleton-shimmer" />
                  <div className="h-4 w-3/4 rounded-md skeleton-shimmer" />
                  <div className="h-4 w-1/3 rounded-md skeleton-shimmer" />
                </div>
              </div>
            ))}
          </div>
        ) : myRooms.length === 0 ? (
          <div className="py-12 text-center text-[#64748B] bg-white rounded-[18px] shadow-clay-soft border border-dashed border-[#E2E8F0]">
            Bạn chưa có phòng trọ nào. Hãy bấm "+ Thêm phòng mới" để tạo bài đăng!
          </div>
        ) : (
          myRooms.map(room => {
            const primaryImg = room.images?.[0]?.imageUrl || 'https://images.unsplash.com/photo-1522708323590-d24dbb6b0267?auto=format&fit=crop&w=400&q=80';
            return (
              <Card key={room.id} className="flex flex-col md:flex-row p-4 gap-6 items-center bg-white rounded-2xl border border-slate-200/90 shadow-xs hover:shadow-md transition-shadow">
                <div className="w-full h-48 md:w-48 md:h-32 bg-slate-100 rounded-xl overflow-hidden shrink-0">
                  <img 
                    src={primaryImg} 
                    className="w-full h-full object-cover" 
                    alt="Room" 
                    onError={(e) => {
                      (e.target as HTMLImageElement).src = 'https://images.unsplash.com/photo-1522708323590-d24dbb6b0267?auto=format&fit=crop&w=400&q=80';
                    }}
                  />
                </div>
                <div className="flex-1 space-y-2">
                  <div className="flex items-start justify-between">
                    <h3 className="font-bold text-h3 text-[#0F172A]">{room.title}</h3>
                    <div className="flex flex-wrap items-center gap-2">
                      {room.isBoosted && (
                        <span className="px-3 py-1 text-caption font-bold rounded-full border bg-amber-50 text-amber-700 border-amber-200 inline-flex items-center gap-1 shadow-xs">
                          <Flame className="w-3.5 h-3.5 fill-amber-500 text-amber-500" /> Đang đẩy tin ({room.boostType || 'VIP'})
                        </span>
                      )}
                      {roomLeaseMap[room.id]?.status === 'PendingSignature' ? (
                        <span className="px-3 py-1 text-caption font-bold rounded-full border bg-amber-50 text-amber-800 border-amber-200 inline-flex items-center gap-1 shadow-xs">
                          <Clock className="w-3.5 h-3.5 text-amber-600" /> Đang ký kết (Chờ khách ký)
                        </span>
                      ) : (Number(room.status) === 1 || roomLeaseMap[room.id]?.status === 'Active') ? (
                        <span className="px-3 py-1 text-caption font-bold rounded-full border bg-blue-50 text-blue-700 border-blue-200 inline-flex items-center gap-1">
                          <CheckCircle2 className="w-3.5 h-3.5 text-blue-600" /> Đã thuê
                        </span>
                      ) : Number(room.status) === 0 ? (
                        <span className="px-3 py-1 text-caption font-bold rounded-full border bg-[#F0FDF4] text-[#16803C] border-[#DCFCE7] inline-flex items-center gap-1">
                          <CheckCircle2 className="w-3.5 h-3.5" /> Đã duyệt (Còn trống)
                        </span>
                      ) : Number(room.status) === 2 ? (
                        <span className="px-3 py-1 text-caption font-bold rounded-full border bg-[#FEF3C7] text-[#D97706] border-[#FDE68A] inline-flex items-center gap-1">
                          <Clock className="w-3.5 h-3.5" /> Chờ phê duyệt
                        </span>
                      ) : Number(room.status) === 3 ? (
                        <span className="px-3 py-1 text-caption font-bold rounded-full border bg-[#FEF2F2] text-[#C62828] border-[#FECACA] inline-flex items-center gap-1">
                          <XCircle className="w-3.5 h-3.5" /> Bị từ chối / Ẩn
                        </span>
                      ) : null}
                    </div>
                  </div>
                  <p className="text-[#64748B] text-caption">{room.address}</p>
                  <div className="flex flex-wrap gap-4 text-caption pt-1">
                    <p><span className="font-semibold text-[#0F172A]">Giá:</span> {Number(room.price).toLocaleString('vi-VN')}₫/tháng</p>
                    <p><span className="font-semibold text-[#0F172A]">Diện tích:</span> {room.area}m²</p>
                    <p><span className="font-semibold text-[#0F172A]">Loại:</span> {room.roomType}</p>
                    {room.utilities && <p><span className="font-semibold text-[#0F172A]">Tiện ích:</span> {room.utilities}</p>}
                  </div>
                  <div className="flex items-center gap-4 text-xs font-semibold text-slate-500 pt-2 border-t border-slate-100 mt-2">
                    <span className="flex items-center gap-1 text-slate-600">
                      <Eye className="w-3.5 h-3.5 text-blue-600" />
                      <span>{(roomStatsMap[room.id]?.views ?? (room as any).viewCount ?? 0).toLocaleString('vi-VN')} lượt xem</span>
                    </span>
                    <span className="flex items-center gap-1 text-slate-600">
                      <Heart className="w-3.5 h-3.5 text-rose-500 fill-rose-500/20" />
                      <span>{(roomStatsMap[room.id]?.saves ?? (room as any).favoriteCount ?? 0).toLocaleString('vi-VN')} lượt quan tâm</span>
                    </span>
                  </div>
                </div>
                <div className="flex md:flex-col gap-2 shrink-0 w-full md:w-auto mt-4 md:mt-0">
                  {roomLeaseMap[room.id]?.status === 'PendingSignature' && (
                    <Button
                      variant="secondary"
                      size="sm"
                      className="w-full inline-flex items-center justify-center gap-1 bg-amber-50 text-amber-900 border-amber-200 hover:bg-amber-100 font-semibold"
                      onClick={() => navigate('/landlord/leases')}
                    >
                      <FileText className="w-3.5 h-3.5 text-amber-700" />
                      <span>Xem HĐ chờ ký</span>
                    </Button>
                  )}
                  <Button 
                    variant="secondary" 
                    size="sm" 
                    className={`w-full inline-flex items-center justify-center gap-1 ${
                      room.isBoosted 
                        ? 'bg-amber-50 text-amber-800 border-amber-200 hover:bg-amber-100 font-semibold' 
                        : 'bg-slate-50 text-[#0F172A] border-slate-200 hover:bg-slate-100'
                    }`}
                    onClick={() => navigate(`/landlord/pricing?tab=boost&roomId=${room.id}`)}
                  >
                    <Flame className="w-3.5 h-3.5 text-amber-500" />
                    {room.isBoosted ? 'Gia hạn đẩy tin' : 'Đẩy tin nổi bật'}
                  </Button>
                  <Button variant="secondary" size="sm" className="w-full inline-flex items-center justify-center gap-1" onClick={() => setEditingRoom(room)}>
                    <Pencil className="w-3.5 h-3.5" /> Chỉnh sửa
                  </Button>
                  <Button 
                    variant="secondary" 
                    size="sm" 
                    className={`w-full inline-flex items-center justify-center gap-1 ${Number(room.status) === 3 ? 'bg-emerald-50 text-emerald-700 border-emerald-200 hover:bg-emerald-100' : 'bg-amber-50 text-amber-700 border-amber-200 hover:bg-amber-100'}`}
                    onClick={() => handleToggleHideRoom(room)}
                  >
                    {Number(room.status) === 3 ? <><Eye className="w-3.5 h-3.5" /> Hiện tin</> : <><EyeOff className="w-3.5 h-3.5" /> Ẩn tin</>}
                  </Button>
                  <Button 
                    variant="secondary" 
                    size="sm" 
                    className="w-full bg-rose-50 text-rose-700 border-rose-200 hover:bg-rose-100 inline-flex items-center justify-center gap-1"
                    onClick={() => handleDeleteRoom(room.id)}
                  >
                    <Trash2 className="w-3.5 h-3.5" /> Xóa
                  </Button>
                </div>
              </Card>
            );
          })
        )}
      </div>

      {/* Add New Room Modal */}
      {createPortal(
        <AnimatePresence>
          {isAdding && (
            <div className="fixed inset-0 z-[100] flex items-center justify-center bg-[#0F172A]/60 backdrop-blur-xs p-4 overflow-y-auto">
              <motion.div
                variants={modalBackdropVariants}
                initial="hidden"
                animate="visible"
                exit="exit"
                onClick={() => setIsAdding(false)}
                className="fixed inset-0"
              />
              <motion.div
                variants={modalContentVariants}
                initial="hidden"
                animate="visible"
                exit="exit"
                role="dialog"
                aria-modal="true"
                className="relative my-auto w-full max-w-2xl p-6 md:p-8 bg-white rounded-2xl shadow-xl border border-[#E2E8F0] max-h-[min(90vh,800px)] overflow-y-auto space-y-6"
              >
                <div className="flex justify-between items-center pb-3 border-b border-[#E2E8F0]">
                  <h2 className="text-h2 font-bold text-[#0F172A]">Thêm phòng trọ mới (Tối ưu ảnh tức thì)</h2>
                  <button onClick={() => setIsAdding(false)} className="text-[#64748B] hover:text-[#0F172A] p-1 rounded-lg">
                    <X className="w-5 h-5" />
                  </button>
                </div>

            <form onSubmit={handleAddNew} className="space-y-5">
              <div>
                <label className="block text-caption font-semibold text-[#64748B] mb-1">Tiêu đề bài đăng *</label>
                <input 
                  type="text" 
                  required
                  value={newRoom.title}
                  onChange={e => setNewRoom({...newRoom, title: e.target.value})}
                  className="w-full bg-[#F8FAFC] shadow-clay-inset border border-[#E2E8F0] rounded-[12px] px-4 py-2.5 text-body text-[#0F172A] focus:outline-none focus:ring-1 focus:ring-[#00153D] focus:bg-white"
                  placeholder="Ví dụ: Căn hộ Studio cao cấp Quận 1 ngập tràn ánh sáng"
                />
              </div>

              <div className="grid grid-cols-1 md:grid-cols-3 gap-4">
                <div>
                  <label className="block text-caption font-semibold text-[#64748B] mb-1">Loại phòng *</label>
                  <select 
                    value={newRoom.roomType}
                    onChange={e => setNewRoom({...newRoom, roomType: e.target.value})}
                    className="w-full bg-[#F8FAFC] shadow-clay-inset border border-[#E2E8F0] rounded-[12px] px-4 py-2.5 text-body text-[#0F172A] focus:outline-none focus:ring-1 focus:ring-[#00153D] focus:bg-white min-h-[44px]"
                  >
                    <option value="Studio">Studio</option>
                    <option value="1 Bedroom">1 Phòng ngủ</option>
                    <option value="2 Bedrooms">2 Phòng ngủ</option>
                    <option value="Phòng trọ">Phòng trọ</option>
                    <option value="Ở ghép / KTX">Ở ghép / KTX</option>
                  </select>
                </div>

                <div>
                  <label className="block text-caption font-semibold text-[#64748B] mb-1">Giá thuê (VNĐ/tháng) *</label>
                  <input 
                    type="number" 
                    required
                    value={newRoom.price || ''}
                    onChange={e => setNewRoom({...newRoom, price: Number(e.target.value)})}
                    className="w-full bg-[#F8FAFC] shadow-clay-inset border border-[#E2E8F0] rounded-[12px] px-4 py-2.5 text-body text-[#0F172A] focus:outline-none focus:ring-1 focus:ring-[#00153D] focus:bg-white"
                    placeholder="4500000"
                  />
                </div>

                <div>
                  <label className="block text-caption font-semibold text-[#64748B] mb-1">Diện tích (m²) *</label>
                  <input 
                    type="number" 
                    required
                    value={newRoom.area || ''}
                    onChange={e => setNewRoom({...newRoom, area: Number(e.target.value)})}
                    className="w-full bg-[#F8FAFC] shadow-clay-inset border border-[#E2E8F0] rounded-[12px] px-4 py-2.5 text-body text-[#0F172A] focus:outline-none focus:ring-1 focus:ring-[#00153D] focus:bg-white"
                    placeholder="30"
                  />
                </div>
              </div>

              <div>
                <label className="block text-caption font-semibold text-[#64748B] mb-1">Địa chỉ chi tiết *</label>
                <input 
                  type="text" 
                  required
                  value={newRoom.address}
                  onChange={e => setNewRoom({...newRoom, address: e.target.value})}
                  className="w-full bg-[#F8FAFC] shadow-clay-inset border border-[#E2E8F0] rounded-[12px] px-4 py-2.5 text-body text-[#0F172A] focus:outline-none focus:ring-1 focus:ring-[#00153D] focus:bg-white"
                  placeholder="Ví dụ: 123 Nguyễn Đình Chiểu, Phường Võ Thị Sáu, Quận 3, TP.HCM"
                />
              </div>

              <div>
                <label className="block text-caption font-semibold text-[#64748B] mb-2">
                  Tiện ích phòng ({newRoom.utilities.length} đã chọn)
                </label>
                <div className="flex flex-wrap gap-2">
                  {UTILITY_OPTIONS.map(util => {
                    const active = newRoom.utilities.includes(util);
                    return (
                      <button
                        key={util}
                        type="button"
                        onClick={() => toggleUtility(util)}
                        className={`px-3 py-1.5 rounded-[10px] text-caption font-semibold transition-[background-color,color,box-shadow,transform] duration-150 ease-out active:scale-95 inline-flex items-center gap-1 ${
                          active 
                            ? 'btn-clay-primary text-white' 
                            : 'bg-[#F8FAFC] text-[#64748B] border border-[#E2E8F0] hover:bg-white hover:text-[#0F172A]'
                        }`}
                      >
                        {active ? <><Check className="w-3.5 h-3.5" /> {util}</> : <><Plus className="w-3.5 h-3.5" /> {util}</>}
                      </button>
                    );
                  })}

                  {newRoom.utilities
                    .filter(u => !UTILITY_OPTIONS.includes(u))
                    .map(customUtil => (
                      <button
                        key={customUtil}
                        type="button"
                        onClick={() => toggleUtility(customUtil)}
                        className="px-3 py-1.5 rounded-[10px] text-caption font-semibold btn-clay-primary text-white inline-flex items-center gap-1"
                      >
                        <Check className="w-3.5 h-3.5" /> {customUtil}
                        <X className="w-3 h-3 hover:text-red-300 ml-0.5" />
                      </button>
                    ))}
                </div>

                <div className="flex gap-2 mt-2.5">
                  <input
                    type="text"
                    value={customUtilityInput}
                    onChange={e => setCustomUtilityInput(e.target.value)}
                    onKeyDown={e => {
                      if (e.key === 'Enter') {
                        e.preventDefault();
                        handleAddCustomUtility(false);
                      }
                    }}
                    placeholder="Thêm tiện ích khác (ví dụ: Nuôi thú cưng, Sân phơi, Khóa vân tay...)"
                    className="flex-1 bg-[#F8FAFC] shadow-clay-inset border border-[#E2E8F0] rounded-[10px] px-3.5 py-1.5 text-caption text-[#0F172A] focus:outline-none focus:bg-white"
                  />
                  <button
                    type="button"
                    onClick={() => handleAddCustomUtility(false)}
                    className="px-3.5 py-1.5 bg-[#00153D] text-white rounded-[10px] text-caption font-semibold hover:bg-[#002266] transition-[background-color,box-shadow,transform] duration-150 ease-out active:scale-95 inline-flex items-center gap-1"
                  >
                    <Plus className="w-3.5 h-3.5" /> Thêm
                  </button>
                </div>
              </div>

              <div>
                <label className="block text-caption font-semibold text-[#64748B] mb-1">Mô tả chi tiết phòng trọ</label>
                <textarea 
                  rows={3}
                  value={newRoom.description}
                  onChange={e => setNewRoom({...newRoom, description: e.target.value})}
                  className="w-full bg-[#F8FAFC] shadow-clay-inset border border-[#E2E8F0] rounded-[12px] px-4 py-2.5 text-body text-[#0F172A] focus:outline-none focus:ring-1 focus:ring-[#00153D] focus:bg-white"
                  placeholder="Mô tả về nội thất, tình trạng phòng, quy định giờ giấc, tiền điện nước..."
                />
              </div>



              <div>
                <label className="block text-caption font-semibold text-[#64748B] mb-2">Hình ảnh thực tế (Tự động nén & Lưu CSDL)</label>
                
                <div className="border-2 border-dashed border-[#CBD5E1] rounded-[14px] p-6 text-center bg-[#F8FAFC] shadow-clay-inset hover:bg-white transition-[background-color,border-color] duration-150 ease-out cursor-pointer relative">
                  <input 
                    type="file" 
                    accept="image/png, image/jpeg, image/jpg, image/webp, image/gif, image/bmp, image/heic, image/heif, image/*, .png, .jpg, .jpeg, .webp, .gif, .bmp, .heic, .heif"
                    multiple
                    className="absolute inset-0 w-full h-full opacity-0 cursor-pointer"
                    onChange={(e) => handleImageUpload(e, false)}
                    disabled={uploadingImage}
                  />
                  <p className="text-body font-semibold text-[#00153D] mb-1 inline-flex items-center justify-center gap-1.5">
                    {uploadingImage ? <><Clock className="w-4 h-4 animate-spin text-[#00153D]" /> Đang tối ưu hóa ảnh...</> : <><ImageIcon className="w-5 h-5 text-[#00153D]" /> Bấm hoặc Kéo thả ảnh thực tế vào đây</>}
                  </p>
                  <p className="text-caption text-[#64748B]">Ảnh tự động nén tối ưu hiển thị sắc nét và lưu trữ trực tiếp vào CSDL.</p>
                </div>

                {newRoom.imageUrls.length > 0 && (
                  <div className="grid grid-cols-3 gap-3 mt-4">
                    {newRoom.imageUrls.map((url, idx) => (
                      <div key={idx} className="relative group rounded-[10px] overflow-hidden border border-[#E2E8F0] h-24 bg-black/5">
                        <img src={url} alt={`Upload ${idx}`} className="w-full h-full object-cover" />
                        <button
                          type="button"
                          onClick={() => removeImage(idx, false)}
                          className="absolute top-1 right-1 bg-red-600 text-white rounded-full w-6 h-6 flex items-center justify-center text-xs font-bold shadow-md hover:bg-red-700"
                        >
                          <X className="w-3.5 h-3.5" />
                        </button>
                      </div>
                    ))}
                  </div>
                )}
              </div>

              <div className="flex justify-end gap-3 pt-4 border-t border-[#E2E8F0]">
                <Button type="button" variant="secondary" onClick={() => setIsAdding(false)}>Hủy</Button>
                <Button type="submit">Đăng tin phòng trọ</Button>
              </div>
            </form>
            </motion.div>
            </div>
          )}
        </AnimatePresence>,
        document.body
      )}

      {/* Edit Room Modal */}
      {createPortal(
        <AnimatePresence>
          {editingRoom && (
            <div className="fixed inset-0 z-[100] flex items-center justify-center bg-[#0F172A]/60 backdrop-blur-xs p-4 overflow-y-auto">
              <motion.div
                variants={modalBackdropVariants}
                initial="hidden"
                animate="visible"
                exit="exit"
                onClick={() => setEditingRoom(null)}
                className="fixed inset-0"
              />
              <motion.div
                variants={modalContentVariants}
                initial="hidden"
                animate="visible"
                exit="exit"
                role="dialog"
                aria-modal="true"
                className="relative my-auto w-full max-w-2xl p-6 md:p-8 bg-white rounded-2xl shadow-xl border border-[#E2E8F0] max-h-[min(90vh,800px)] overflow-y-auto space-y-6"
              >
                <div className="flex justify-between items-center pb-3 border-b border-[#E2E8F0]">
                  <h2 className="text-h2 font-bold text-[#0F172A]">Chỉnh sửa bài đăng phòng trọ</h2>
                  <button onClick={() => setEditingRoom(null)} className="text-[#64748B] hover:text-[#0F172A] p-1 rounded-lg">
                    <X className="w-5 h-5" />
                  </button>
                </div>

            <form onSubmit={handleSaveEdit} className="space-y-5">
              <div>
                <label className="block text-caption font-semibold text-[#64748B] mb-1">Tiêu đề</label>
                <input 
                  type="text" 
                  value={editingRoom.title}
                  onChange={e => setEditingRoom({...editingRoom, title: e.target.value})}
                  className="w-full bg-[#F8FAFC] shadow-clay-inset border border-[#E2E8F0] rounded-[12px] px-4 py-2.5 text-body text-[#0F172A] focus:outline-none focus:ring-1 focus:ring-[#00153D] focus:bg-white"
                />
              </div>

              <div className="grid grid-cols-1 md:grid-cols-3 gap-4">
                <div>
                  <label className="block text-caption font-semibold text-[#64748B] mb-1">Loại phòng</label>
                  <select 
                    value={editingRoom.roomType || 'Studio'}
                    onChange={e => setEditingRoom({...editingRoom, roomType: e.target.value})}
                    className="w-full bg-[#F8FAFC] shadow-clay-inset border border-[#E2E8F0] rounded-[12px] px-4 py-2.5 text-body text-[#0F172A] focus:outline-none focus:ring-1 focus:ring-[#00153D] focus:bg-white min-h-[44px]"
                  >
                    <option value="Studio">Studio</option>
                    <option value="1 Bedroom">1 Phòng ngủ</option>
                    <option value="2 Bedrooms">2 Phòng ngủ</option>
                    <option value="Phòng trọ">Phòng trọ</option>
                    <option value="Ở ghép / KTX">Ở ghép / KTX</option>
                  </select>
                </div>

                <div>
                  <label className="block text-caption font-semibold text-[#64748B] mb-1">Giá thuê (VNĐ/tháng)</label>
                  <input 
                    type="number" 
                    value={editingRoom.price}
                    onChange={e => setEditingRoom({...editingRoom, price: Number(e.target.value)})}
                    className="w-full bg-[#F8FAFC] shadow-clay-inset border border-[#E2E8F0] rounded-[12px] px-4 py-2.5 text-body text-[#0F172A] focus:outline-none focus:ring-1 focus:ring-[#00153D] focus:bg-white"
                  />
                </div>

                <div>
                  <label className="block text-caption font-semibold text-[#64748B] mb-1">Diện tích (m²)</label>
                  <input 
                    type="number" 
                    value={editingRoom.area}
                    onChange={e => setEditingRoom({...editingRoom, area: Number(e.target.value)})}
                    className="w-full bg-[#F8FAFC] shadow-clay-inset border border-[#E2E8F0] rounded-[12px] px-4 py-2.5 text-body text-[#0F172A] focus:outline-none focus:ring-1 focus:ring-[#00153D] focus:bg-white"
                  />
                </div>
              </div>

              <div>
                <label className="block text-caption font-semibold text-[#64748B] mb-1">Trạng thái phòng</label>
                <select 
                  value={editingRoom.status}
                  onChange={e => setEditingRoom({...editingRoom, status: Number(e.target.value)})}
                  className="w-full bg-[#F8FAFC] shadow-clay-inset border border-[#E2E8F0] rounded-[12px] px-4 py-2.5 text-body text-[#0F172A] focus:outline-none focus:ring-1 focus:ring-[#00153D] focus:bg-white min-h-[44px]"
                >
                  <option value={0}>Đã duyệt (Công khai - Còn trống)</option>
                  <option value={2}>Chờ phê duyệt (Admin)</option>
                  <option value={1}>Đã thuê</option>
                  <option value={3}>Tạm ẩn / Từ chối</option>
                </select>
              </div>

              <div>
                <label className="block text-caption font-semibold text-[#64748B] mb-1">Địa chỉ chi tiết</label>
                <input 
                  type="text" 
                  value={editingRoom.address}
                  onChange={e => setEditingRoom({...editingRoom, address: e.target.value})}
                  className="w-full bg-[#F8FAFC] shadow-clay-inset border border-[#E2E8F0] rounded-[12px] px-4 py-2.5 text-body text-[#0F172A] focus:outline-none focus:ring-1 focus:ring-[#00153D] focus:bg-white"
                />
              </div>

              <div>
                <label className="block text-caption font-semibold text-[#64748B] mb-2">Tiện ích đi kèm</label>
                <div className="flex flex-wrap gap-2">
                  {UTILITY_OPTIONS.map(util => {
                    const currentUtils = editingRoom.utilities ? editingRoom.utilities.split(',').map(u => u.trim()) : [];
                    const active = currentUtils.includes(util);
                    return (
                      <button
                        key={util}
                        type="button"
                        onClick={() => toggleUtility(util, true)}
                        className={`px-3 py-1.5 rounded-[10px] text-caption font-semibold transition-[background-color,color,box-shadow,transform] duration-150 ease-out active:scale-95 inline-flex items-center gap-1 ${
                          active 
                            ? 'btn-clay-primary text-white' 
                            : 'bg-[#F8FAFC] text-[#64748B] border border-[#E2E8F0] hover:bg-white hover:text-[#0F172A]'
                        }`}
                      >
                        {active ? <><Check className="w-3.5 h-3.5" /> {util}</> : <><Plus className="w-3.5 h-3.5" /> {util}</>}
                      </button>
                    );
                  })}

                  {(editingRoom.utilities ? editingRoom.utilities.split(',').map(u => u.trim()) : [])
                    .filter(u => !UTILITY_OPTIONS.includes(u) && u.length > 0)
                    .map(customUtil => (
                      <button
                        key={customUtil}
                        type="button"
                        onClick={() => toggleUtility(customUtil, true)}
                        className="px-3 py-1.5 rounded-[10px] text-caption font-semibold btn-clay-primary text-white inline-flex items-center gap-1"
                      >
                        <Check className="w-3.5 h-3.5" /> {customUtil}
                        <X className="w-3 h-3 hover:text-red-300 ml-0.5" />
                      </button>
                    ))}
                </div>

                <div className="flex gap-2 mt-2.5">
                  <input
                    type="text"
                    value={customUtilityEditInput}
                    onChange={e => setCustomUtilityEditInput(e.target.value)}
                    onKeyDown={e => {
                      if (e.key === 'Enter') {
                        e.preventDefault();
                        handleAddCustomUtility(true);
                      }
                    }}
                    placeholder="Thêm tiện ích khác..."
                    className="flex-1 bg-[#F8FAFC] shadow-clay-inset border border-[#E2E8F0] rounded-[10px] px-3.5 py-1.5 text-caption text-[#0F172A] focus:outline-none focus:bg-white"
                  />
                  <button
                    type="button"
                    onClick={() => handleAddCustomUtility(true)}
                    className="px-3.5 py-1.5 bg-[#00153D] text-white rounded-[10px] text-caption font-semibold hover:bg-[#002266] transition-[background-color,box-shadow,transform] duration-150 ease-out active:scale-95 inline-flex items-center gap-1"
                  >
                    <Plus className="w-3.5 h-3.5" /> Thêm
                  </button>
                </div>
              </div>

              <div>
                <label className="block text-caption font-semibold text-[#64748B] mb-1">Mô tả chi tiết</label>
                <textarea 
                  rows={3}
                  value={editingRoom.description || ''}
                  onChange={e => setEditingRoom({...editingRoom, description: e.target.value})}
                  className="w-full bg-[#F8FAFC] shadow-clay-inset border border-[#E2E8F0] rounded-[12px] px-4 py-2.5 text-body text-[#0F172A] focus:outline-none focus:ring-1 focus:ring-[#00153D] focus:bg-white"
                />
              </div>

              <div>
                <label className="block text-caption font-semibold text-[#64748B] mb-2">Thêm ảnh thực tế mới</label>
                <div className="border-2 border-dashed border-[#CBD5E1] rounded-[14px] p-6 text-center bg-[#F8FAFC] shadow-clay-inset hover:bg-white transition-[background-color,border-color] duration-150 ease-out cursor-pointer relative">
                  <input 
                    type="file" 
                    accept="image/png, image/jpeg, image/jpg, image/webp, image/gif, image/bmp, image/heic, image/heif, image/*, .png, .jpg, .jpeg, .webp, .gif, .bmp, .heic, .heif"
                    multiple
                    className="absolute inset-0 w-full h-full opacity-0 cursor-pointer"
                    onChange={(e) => handleImageUpload(e, true)}
                  />
                  <p className="text-body font-semibold text-[#00153D] mb-1 inline-flex items-center justify-center gap-2">
                    <Camera className="w-5 h-5 text-[#00153D]" />
                    <span>Bấm để thêm ảnh phòng vào bài trọ này</span>
                  </p>
                </div>

                {editingRoom.images && editingRoom.images.length > 0 && (
                  <div className="grid grid-cols-3 gap-3 mt-4">
                    {editingRoom.images.map((img, idx) => (
                      <div key={idx} className="relative group rounded-[10px] overflow-hidden border border-[#E2E8F0] h-24 bg-black/5">
                        <img src={img.imageUrl} alt={`Room ${idx}`} className="w-full h-full object-cover" />
                        <button
                          type="button"
                          onClick={() => removeImage(idx, true)}
                          className="absolute top-1 right-1 bg-red-600 text-white rounded-full w-6 h-6 flex items-center justify-center text-xs font-bold shadow-md hover:bg-red-700"
                          aria-label="Xóa ảnh"
                        >
                          <X className="w-3.5 h-3.5" />
                        </button>
                      </div>
                    ))}
                  </div>
                )}
              </div>

              <div className="flex justify-end gap-3 pt-4 border-t border-[#E2E8F0]">
                <Button type="button" variant="secondary" onClick={() => setEditingRoom(null)}>Hủy</Button>
                <Button type="submit">Lưu thay đổi</Button>
              </div>
            </form>
            </motion.div>
            </div>
          )}
        </AnimatePresence>,
        document.body
      )}
    </PageMotion>
  );
}
