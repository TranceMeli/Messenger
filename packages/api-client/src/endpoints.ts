import type { AxiosInstance } from 'axios'
import type {
  AuthResponse,
  ChatMessageDto,
  ConversationList,
  BlockedUser,
  Device,
  Goal,
  GroupDetail,
  GroupSummary,
  InterestCategory,
  SuggestedInterest,
  SuggestInterestResult,
  LoginRequest,
  MatchingPreferences,
  MatchingProfile,
  MatchingStatus,
  MessagePage,
  MessageReceipts,
  ModerationDecision,
  ModerationNotice,
  ModerationReport,
  Profile,
  RegisterRequest,
  ReportReason,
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
      mySuggestions: () =>
        http.get<SuggestedInterest[]>('/api/catalog/interests/suggestions').then((r) => r.data),
      suggestInterest: (categoryId: number, name: string) =>
        http
          .post<SuggestInterestResult>('/api/catalog/interests/suggestions', { categoryId, name })
          .then((r) => r.data),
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
    chat: {
      list: () => http.get<ConversationList>('/api/conversations').then((r) => r.data),
      groupConversation: (groupId: string) =>
        http
          .get<{ conversationId: string }>(`/api/groups/${groupId}/conversation`)
          .then((r) => r.data.conversationId),
      /** Öffnet die private Unterhaltung mit einer Person aus einer gemeinsamen Gruppe oder legt sie an. */
      startDirect: (userId: string) =>
        http
          .post<{ conversationId: string }>('/api/conversations/direct', { userId })
          .then((r) => r.data.conversationId),
      /** Ohne Angabe die neuesten Nachrichten, `before` blättert zurück, `afterSeq` lädt nach. */
      messages: (id: string, params: { before?: number; afterSeq?: number; limit?: number } = {}) =>
        http.get<MessagePage>(`/api/conversations/${id}/messages`, { params }).then((r) => r.data),
      /** Wiederholt der Client dieselbe `clientMessageId`, kommt die gespeicherte Nachricht zurück. */
      send: (id: string, clientMessageId: string, body: string) =>
        http
          .post<ChatMessageDto>(`/api/conversations/${id}/messages`, { clientMessageId, body })
          .then((r) => r.data),
      reportMessage: (id: string, seq: number, reason: ReportReason, details: string | null) =>
        http
          .post(`/api/conversations/${id}/messages/${seq}/report`, { reason, details })
          .then(() => undefined),
      read: (id: string, upToSeq: number) =>
        http.post(`/api/conversations/${id}/read`, { upToSeq }).then(() => undefined),
      delivered: (id: string, upToSeq: number) =>
        http.post(`/api/conversations/${id}/delivered`, { upToSeq }).then(() => undefined),
      receipts: (id: string, seq: number) =>
        http
          .get<MessageReceipts>(`/api/conversations/${id}/messages/${seq}/receipts`)
          .then((r) => r.data),
      mute: (id: string, muted: boolean) =>
        http.put(`/api/conversations/${id}/mute`, { muted }).then(() => undefined),
    },
    blocks: {
      list: () => http.get<BlockedUser[]>('/api/blocks').then((r) => r.data),
      block: (userId: string) => http.put(`/api/blocks/${userId}`).then(() => undefined),
      unblock: (userId: string) => http.delete(`/api/blocks/${userId}`).then(() => undefined),
    },
    moderation: {
      reports: (groupId: string) =>
        http.get<ModerationReport[]>(`/api/groups/${groupId}/reports`).then((r) => r.data),
      decide: (
        groupId: string,
        reportId: string,
        action: ModerationDecision,
        note: string | null,
      ) =>
        http
          .post(`/api/groups/${groupId}/reports/${reportId}/decision`, { action, note })
          .then(() => undefined),
      notices: () => http.get<ModerationNotice[]>('/api/notices').then((r) => r.data),
      acknowledge: (id: string) =>
        http.post(`/api/notices/${id}/acknowledge`).then(() => undefined),
    },
    groups: {
      mine: () => http.get<GroupSummary[]>('/api/groups/mine').then((r) => r.data),
      detail: (id: string) => http.get<GroupDetail>(`/api/groups/${id}`).then((r) => r.data),
      updateInfo: (id: string, name: string, description: string | null) =>
        http.put(`/api/groups/${id}`, { name, description }).then(() => undefined),
      setRole: (id: string, userId: string, role: 'Member' | 'Moderator') =>
        http.put(`/api/groups/${id}/members/${userId}/role`, { role }).then(() => undefined),
      report: (id: string, userId: string, reason: ReportReason, details: string | null) =>
        http
          .post(`/api/groups/${id}/members/${userId}/report`, { reason, details })
          .then(() => undefined),
      leave: (id: string) => http.post(`/api/groups/${id}/leave`).then(() => undefined),
      mute: (id: string, muted: boolean) =>
        http.put(`/api/groups/${id}/mute`, { muted }).then(() => undefined),
    },
  }
}

export type Api = ReturnType<typeof createApi>
