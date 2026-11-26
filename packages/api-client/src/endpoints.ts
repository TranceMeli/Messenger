import type { AxiosInstance } from 'axios'
import type {
  AuthResponse,
  Device,
  Goal,
  GroupSummary,
  InterestCategory,
  LoginRequest,
  MatchingPreferences,
  MatchingProfile,
  MatchingStatus,
  Profile,
  RegisterRequest,
  UpdateProfileRequest,
} from '@weeoo/models'
import { CSRF_HEADER } from './client'

export function createApi(http: AxiosInstance) {
  return {
    auth: {
      register: (body: RegisterRequest) =>
        http.post<AuthResponse>('/api/auth/register', body).then((r) => r.data),
      login: (body: LoginRequest) =>
        http.post<AuthResponse>('/api/auth/login', body).then((r) => r.data),
      logout: () => http.post('/api/auth/logout', {}, { headers: { [CSRF_HEADER]: '1' } }),
    },
    profile: {
      getMine: () => http.get<Profile>('/api/profile/me').then((r) => r.data),
      updateMine: (body: UpdateProfileRequest) =>
        http.put<Profile>('/api/profile/me', body).then((r) => r.data),
    },
    devices: {
      list: () => http.get<Device[]>('/api/devices').then((r) => r.data),
      revoke: (id: string) => http.delete(`/api/devices/${id}`),
      revokeOthers: () =>
        http.post<{ revoked: number }>('/api/devices/revoke-others').then((r) => r.data),
    },
    catalog: {
      interests: () => http.get<InterestCategory[]>('/api/catalog/interests').then((r) => r.data),
      goals: () => http.get<Goal[]>('/api/catalog/goals').then((r) => r.data),
    },
    matching: {
      getMine: () => http.get<MatchingProfile>('/api/matching/me').then((r) => r.data),
      setInterests: (interestIds: number[]) =>
        http
          .put<MatchingProfile>('/api/matching/me/interests', { interestIds })
          .then((r) => r.data),
      setGoals: (goalIds: number[]) =>
        http.put<MatchingProfile>('/api/matching/me/goals', { goalIds }).then((r) => r.data),
      updatePreferences: (preferences: MatchingPreferences) =>
        http.put<MatchingProfile>('/api/matching/me/preferences', preferences).then((r) => r.data),
      completeOnboarding: () =>
        http.post<MatchingProfile>('/api/matching/me/onboarding/complete').then((r) => r.data),
      status: () => http.get<MatchingStatus>('/api/matching/me/status').then((r) => r.data),
    },
    groups: {
      mine: () => http.get<GroupSummary[]>('/api/groups/mine').then((r) => r.data),
    },
  }
}

export type Api = ReturnType<typeof createApi>
