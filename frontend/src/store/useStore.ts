import { create } from 'zustand';
import { persist } from 'zustand/middleware';
import { authApi, roomsApi, messagesApi, imagesApi, favoritesApi } from '../services/api';

export type Role = 'Guest' | 'Tenant' | 'Landlord' | 'Admin';

export interface User {
  id: string;
  name: string;
  email: string;
  role: Role;
  avatar?: string;
  token?: string;
}

export interface Listing {
  id: string;
  title: string;
  price: number;
  area?: number;
  utilities?: string;
  address: string;
  image: string;
  type: string;
  landlordId: string;
  status: 'Available' | 'Rented' | 'PendingApproval' | 'Hidden';
  isVerifiedLandlord?: boolean;
  trustScore?: number;
  views?: number;
  leads?: number;
  isBoosted?: boolean;
  boostType?: string;
  boostExpiresAt?: string;
  latitude?: number;
  longitude?: number;
  distanceKm?: number;
  virtual3DUrl?: string;
  createdAt?: string;
}

export interface Message {
  id: string;
  senderId: string;
  receiverId: string;
  text: string;
  timestamp: string;
}

export interface RoommateProfile {
  id: string;
  customerId?: string;
  name: string;
  age?: number;
  major: string;
  image: string;
  matchScore?: number | null;
  budget: string;
  bio: string;
  tags: string[];
  roomId?: string;
  roomTitle?: string;
  roomAddress?: string;
  roomPrice?: number;
  roomImageUrl?: string;
}

interface AppState {
  currentUser: User | null;
  listings: Listing[];
  messages: Message[];
  likedRoommates: RoommateProfile[];
  favoriteRoomIds: string[];
  isLoadingApi: boolean;
  setCurrentUserFromApi: (user: any, token: string) => void;
  loginWithApi: (email: string, pass: string, captchaToken?: string, captchaAnswer?: string) => Promise<any>;
  loginWithGoogleApi: (idToken: string, role?: number) => Promise<any>;
  verifyMfaWithApi: (email: string, mfaSessionToken: string, otpCode: string) => Promise<any>;
  logout: () => void;
  fetchFavorites: () => Promise<void>;
  toggleFavoriteWithApi: (roomId: string, forceNextState?: boolean) => Promise<boolean>;
  fetchListings: (params?: Parameters<typeof roomsApi.getRooms>[0]) => Promise<void>;
  addListing: (listing: Omit<Listing, 'id' | 'landlordId'>) => void;
  createListingWithApi: (data: any) => Promise<{ success: boolean; message?: string }>;
  updateListing: (id: string, updates: Partial<Listing>) => void;
  sendMessage: (receiverId: string, text: string) => void;
  sendMessageWithApi: (receiverId: string, text: string) => Promise<boolean>;
  fetchMessageHistoryWithApi: (otherUserId: string) => Promise<void>;
  updateUser: (updates: Partial<User>) => void;
  addLikedRoommate: (profile: RoommateProfile) => void;
  removeLikedRoommate: (id: string) => void;
  syncLikedRoommates: (profiles: RoommateProfile[]) => void;
  clearLikedRoommates: () => void;
  uploadImageToCloudinary: (file: File) => Promise<string | null>;
}

export const useStore = create<AppState>()(
  persist(
    (set, get) => ({
      currentUser: null,
      listings: [],
      messages: [],
      likedRoommates: [],
      favoriteRoomIds: [],
      isLoadingApi: false,

      setCurrentUserFromApi: (user: any, token: string) => {
        const roleMap: Record<number, Role> = { 0: 'Tenant', 1: 'Landlord', 2: 'Admin' };
        set({
          currentUser: {
            id: user.id,
            name: user.fullName,
            email: user.email,
            role: roleMap[user.role] || (typeof user.role === 'string' ? user.role : 'Tenant'),
            avatar: user.avatarUrl || 'https://images.unsplash.com/photo-1535713875002-d1d0cf377fde?auto=format&fit=crop&w=200&q=80',
            token: token
          }
        });
        get().fetchFavorites();
      },

      loginWithApi: async (email, password, captchaToken, captchaAnswer) => {
        try {
          set({ isLoadingApi: true });
          const res = await authApi.login(email, password, captchaToken, captchaAnswer);
          if (res?.user && res?.token) {
            get().setCurrentUserFromApi(res.user, res.token);
          }
          set({ isLoadingApi: false });
          return res;
        } catch (err) {
          set({ isLoadingApi: false });
          throw err;
        }
      },

      loginWithGoogleApi: async (idToken, role) => {
        try {
          set({ isLoadingApi: true });
          const res = await authApi.loginWithGoogle(idToken, role);
          if (res?.user && res?.token) {
            get().setCurrentUserFromApi(res.user, res.token);
          }
          set({ isLoadingApi: false });
          return res;
        } catch (err) {
          set({ isLoadingApi: false });
          throw err;
        }
      },

      verifyMfaWithApi: async (email, mfaSessionToken, otpCode) => {
        try {
          set({ isLoadingApi: true });
          const res = await authApi.verifyMfa({ email, mfaSessionToken, otpCode });
          if (res?.user && res?.token) {
            get().setCurrentUserFromApi(res.user, res.token);
          }
          set({ isLoadingApi: false });
          return res;
        } catch (err) {
          set({ isLoadingApi: false });
          throw err;
        }
      },

      logout: () => {
        authApi.logout();
        set({ currentUser: null, likedRoommates: [], favoriteRoomIds: [] });
      },

      fetchFavorites: async () => {
        if (!get().currentUser) return;
        try {
          const favs = await favoritesApi.getFavorites();
          if (Array.isArray(favs)) {
            const ids = favs.map((f: any) => (f.id || f.roomId || f.Id || '').toString()).filter(Boolean);
            set({ favoriteRoomIds: ids });
          }
        } catch (err) {
          console.warn('Failed to fetch user favorites:', err);
        }
      },

      toggleFavoriteWithApi: async (roomId: string, forceNextState?: boolean) => {
        const currentUser = get().currentUser;
        if (!currentUser) return false;

        const currentIds = get().favoriteRoomIds;
        const isCurrentlySaved = currentIds.includes(roomId);
        const shouldSave = forceNextState !== undefined ? forceNextState : !isCurrentlySaved;

        const nextIds = shouldSave 
          ? (currentIds.includes(roomId) ? currentIds : [...currentIds, roomId])
          : currentIds.filter(id => id !== roomId);

        // Optimistic store update
        set({ favoriteRoomIds: nextIds });

        try {
          if (shouldSave) {
            await favoritesApi.addFavorite(roomId);
          } else {
            await favoritesApi.removeFavorite(roomId);
          }
          return shouldSave;
        } catch (err) {
          // Revert store state on failure
          set({ favoriteRoomIds: currentIds });
          throw err;
        }
      },

      fetchListings: async (params) => {
        try {
          const res = await roomsApi.getRooms({ pageSize: 50, ...params });
          if (res?.data && Array.isArray(res.data)) {
            const statusMap: Record<number, 'Available' | 'Rented' | 'PendingApproval' | 'Hidden'> = {
              0: 'Available',
              1: 'Rented',
              2: 'PendingApproval',
              3: 'Hidden'
            };
            const apiListings: Listing[] = res.data.map((r: any) => ({
              id: r.id,
              title: r.title,
              price: Number(r.price),
              address: r.address,
              image: r.images?.[0]?.imageUrl || 'https://images.unsplash.com/photo-1522708323590-d24dbb6b0267?auto=format&fit=crop&w=400&q=80',
              type: r.roomType || 'Studio',
              landlordId: r.landlordId,
              status: statusMap[r.status] || 'Available',
              isVerifiedLandlord: r.isVerifiedLandlord ?? false,
              isBoosted: !!r.isBoosted,
              boostType: r.boostType,
              boostExpiresAt: r.boostExpiresAt,
              area: Number(r.area || 25),
              utilities: r.utilities || '',
              latitude: r.latitude,
              longitude: r.longitude,
              distanceKm: r.distanceKm,
              virtual3DUrl: r.virtual3DUrl,
              createdAt: r.createdAt
            }));
            set({ listings: apiListings });
          }
        } catch (err) {
          console.warn('API fetchListings failed, using local listings:', err);
        }
      },

      addListing: (listing) => {
        // ponytail: forward to real API instead of fake in-memory state
        get().createListingWithApi(listing);
      },

      createListingWithApi: async (data) => {
        try {
          await roomsApi.createRoom(data);
          get().fetchListings();
          return { success: true };
        } catch (err: any) {
          console.error('API createRoom failed:', err);
          return { success: false, message: err?.message || 'Không thể tạo bài đăng.' };
        }
      },

      updateListing: (id, updates) => set((state) => ({
        listings: state.listings.map(l => l.id === id ? { ...l, ...updates } : l)
      })),

      sendMessage: (receiverId, text) => {
        // ponytail: forward to real API with optimistic UI instead of fake in-memory state
        get().sendMessageWithApi(receiverId, text);
      },

      sendMessageWithApi: async (receiverId, text) => {
        const currentUserId = get().currentUser?.id || '';
        const tempId = `temp-${Date.now()}`;
        const optimisticMsg: Message = {
          id: tempId,
          senderId: currentUserId,
          receiverId,
          text,
          timestamp: new Date().toISOString()
        };
        // ponytail: optimistic UI update so user sees sent message immediately with 0ms perceived lag
        set(state => ({ messages: [...state.messages, optimisticMsg] }));

        try {
          const res = await messagesApi.sendMessage(receiverId, text);
          const realId = (res?.id || res?.data?.id || '').toString();
          if (realId) {
            set(state => ({
              messages: state.messages.map(m => m.id === tempId ? { ...m, id: realId, timestamp: res?.data?.timestamp || m.timestamp } : m)
            }));
          }
          return true;
        } catch (err) {
          console.error('API sendMessage failed:', err);
          // Rollback optimistic message if send failed
          set(state => ({
            messages: state.messages.filter(m => m.id !== tempId)
          }));
          return false;
        }
      },

      fetchMessageHistoryWithApi: async (otherUserId: string) => {
        if (!otherUserId) return;
        try {
          const res = await messagesApi.getHistory(otherUserId);
          if (Array.isArray(res)) {
            const currentUserId = (get().currentUser?.id || '').toLowerCase();
            const otherId = otherUserId.toLowerCase();
            const mapped: Message[] = res.map((m: any) => ({
              id: (m.id || m.Id || Math.random().toString(36).substring(2, 9)).toString(),
              senderId: (m.senderId || m.SenderId || '').toString(),
              receiverId: (m.receiverId || m.ReceiverId || '').toString(),
              text: m.content || m.Content || m.text || '',
              timestamp: m.sentAt || m.SentAt || m.timestamp || new Date().toISOString()
            }));

            const currentMessages = get().messages;
            const otherUserMessages = currentMessages.filter(m => {
              const s = (m.senderId || '').toLowerCase();
              const r = (m.receiverId || '').toLowerCase();
              const isCurrentPair = (s === currentUserId && r === otherId) || (s === otherId && r === currentUserId);
              return !isCurrentPair;
            });

            set({ messages: [...otherUserMessages, ...mapped] });
          }
        } catch (err) {
          console.warn('Failed to fetch message history:', err);
        }
      },

      updateUser: (updates) => set((state) => ({
        currentUser: state.currentUser ? { ...state.currentUser, ...updates } : null
      })),

      addLikedRoommate: (profile) => set((state) => ({
        likedRoommates: state.likedRoommates.find(r => (r.customerId && r.customerId === profile.customerId) || r.id === profile.id) 
          ? state.likedRoommates 
          : [...state.likedRoommates, profile]
      })),

      removeLikedRoommate: (id) => set((state) => ({
        likedRoommates: state.likedRoommates.filter(r => r.id !== id && r.customerId !== id)
      })),

      syncLikedRoommates: (profiles) => set((state) => {
        if (!state.likedRoommates.length || !profiles.length) return state;
        const byId = new Map(profiles.map(p => [p.id, p]));
        const byCustomer = new Map(profiles.filter(p => p.customerId).map(p => [p.customerId as string, p]));
        let changed = false;
        const updated = state.likedRoommates.map(saved => {
          const fresh = byId.get(saved.id) || (saved.customerId ? byCustomer.get(saved.customerId) : undefined);
          if (!fresh) return saved;
          if (saved.matchScore !== fresh.matchScore || saved.image !== fresh.image || saved.roomPrice !== fresh.roomPrice) {
            changed = true;
            return { ...saved, matchScore: fresh.matchScore, image: fresh.image, roomPrice: fresh.roomPrice, roomImageUrl: fresh.roomImageUrl };
          }
          return saved;
        });
        return changed ? { likedRoommates: updated } : state;
      }),

      clearLikedRoommates: () => set({ likedRoommates: [] }),

      uploadImageToCloudinary: async (file) => {
        try {
          const res = await imagesApi.uploadImage(file);
          return res.imageUrl;
        } catch (err: any) {
          console.error('Cloudinary Upload failed:', err);
          throw err;
        }
      }
    }),
    {
      name: 'dormi-storage-v5',
      partialize: (state) => ({
        currentUser: state.currentUser,
        favoriteRoomIds: state.favoriteRoomIds,
        likedRoommates: (state.likedRoommates || []).filter(
          r => r && r.customerId && !['Alex', 'Sarah', 'Minh'].includes(r.name)
        )
      })
    }
  )
);

// Keep in-memory Zustand auth state synchronized when api.ts clears expired tokens
if (typeof window !== 'undefined') {
  window.addEventListener('dormi:unauthorized', () => {
    if (useStore.getState().currentUser) {
      useStore.getState().logout();
    }
  });
}

// One-time sanitization of legacy browser localStorage to prevent mock data leaks
try {
  const legacyStore = localStorage.getItem('dormi-storage');
  if (legacyStore) {
    localStorage.removeItem('dormi-storage');
  }
} catch {}
