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
  Reaction,
  ReactionDetail,
  ModerationDecision,
  ModerationNotice,
  ModerationReport,
  Profile,
  RegisterRequest,
  SearchResult,
  PushConfig,
  PushSubscriptionBody,
  SearchScope,
  UserSettings,
  ReportReason,
  UpdateProfileRequest,
  RegistrationPending,
  LocalMail,
  AppReport,
} from '@weeoo/models'
import { CSRF_HEADER } from './client'

export function createApi(http: AxiosInstance) {
  return {
    auth: {
      /** Mit Bestätigungspflicht kommt `RegistrationPending` (noch keine Sitzung), sonst die Sitzung. */
      register: (body: RegisterRequest) =>
        http
          .post<AuthResponse | RegistrationPending>('/api/auth/register', body)
          .then((r) => r.data),
      confirmEmail: (userId: string, token: string) =>
        http.post('/api/auth/confirm-email', { userId, token }).then(() => undefined),
      resendConfirmation: (email: string) =>
        http.post('/api/auth/resend-confirmation', { email }).then(() => undefined),
      forgotPassword: (email: string) =>
        http.post('/api/auth/forgot-password', { email }).then(() => undefined),
      resetPassword: (userId: string, token: string, newPassword: string) =>
        http.post('/api/auth/reset-password', { userId, token, newPassword }).then(() => undefined),
      login: (body: LoginRequest) =>
        http.post<AuthResponse>('/api/auth/login', body).then((r) => r.data),
      logout: () => http.post('/api/auth/logout', {}, { headers: { [CSRF_HEADER]: '1' } }),
    },
    profile: {
      getMine: () => http.get<Profile>('/api/profile/me').then((r) => r.data),
      updateMine: (body: UpdateProfileRequest) =>
        http.put<Profile>('/api/profile/me', body).then((r) => r.data),
    },
    push: {
      config: () => http.get<PushConfig>('/api/push/config').then((r) => r.data),
      subscribe: (body: PushSubscriptionBody) =>
        http.put('/api/push/subscription', body).then(() => undefined),
      // POST statt DELETE: Die Adresse des Abonnements ist ein Geheimnis und gehört nicht in eine URL.
      unsubscribe: (endpoint: string) =>
        http.post('/api/push/subscription/remove', { endpoint }).then(() => undefined),
      test: () => http.post('/api/push/test').then(() => undefined),
    },
    settings: {
      get: () => http.get<UserSettings>('/api/settings').then((r) => r.data),
      update: (body: UserSettings) =>
        http.put<UserSettings>('/api/settings', body).then((r) => r.data),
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
      send: (id: string, clientMessageId: string, body: string, replyToMessageId?: string) =>
        http
          .post<ChatMessageDto>(`/api/conversations/${id}/messages`, {
            clientMessageId,
            body,
            replyToMessageId: replyToMessageId ?? null,
          })
          .then((r) => r.data),
      /**
       * Sendet eine Nachricht mit einer Datei. `onProgress` meldet den Fortschritt in Prozent, mit `signal` lässt sich
       * der Upload abbrechen.
       */
      sendAttachment: (
        id: string,
        clientMessageId: string,
        file: File,
        options: {
          caption?: string
          replyToMessageId?: string
          signal?: AbortSignal
          onProgress?: (percent: number) => void
        } = {},
      ) => {
        const form = new FormData()
        form.append('clientMessageId', clientMessageId)
        if (options.caption) form.append('caption', options.caption)
        if (options.replyToMessageId) form.append('replyToMessageId', options.replyToMessageId)
        form.append('file', file, file.name)
        return http
          .post<ChatMessageDto>(`/api/conversations/${id}/attachments`, form, {
            // Ohne feste Angabe setzt der Browser den Inhaltstyp samt Trenner selbst.
            headers: { 'Content-Type': undefined },
            signal: options.signal,
            onUploadProgress: (e) => {
              if (e.total)
                options.onProgress?.(Math.min(100, Math.round((e.loaded / e.total) * 100)))
            },
          })
          .then((r) => r.data)
      },
      /** Die Datei einer Nachricht oder ihre Vorschau, mit Anmeldung geladen. */
      attachment: (id: string, seq: number, thumbnail = false) =>
        http
          .get<Blob>(`/api/conversations/${id}/messages/${seq}/attachment`, {
            params: thumbnail ? { thumbnail: true } : undefined,
            responseType: 'blob',
          })
          .then((r) => r.data),
      /** Setzt oder entfernt eine Reaktion (feste Auswahl). Antwort: die Zähler der Nachricht. */
      setReaction: (id: string, seq: number, emoji: string, active: boolean) =>
        http
          .put<Reaction[]>(`/api/conversations/${id}/messages/${seq}/reaction`, { emoji, active })
          .then((r) => r.data),
      /** Wer wie reagiert hat. */
      reactions: (id: string, seq: number) =>
        http
          .get<ReactionDetail[]>(`/api/conversations/${id}/messages/${seq}/reactions`)
          .then((r) => r.data),
      reportMessage: (id: string, seq: number, reason: ReportReason, details: string | null) =>
        http
          .post(`/api/conversations/${id}/messages/${seq}/report`, { reason, details })
          .then(() => undefined),
      /** Ändert den Text einer eigenen Nachricht (nur im Bearbeitungsfenster). */
      editMessage: (id: string, seq: number, body: string) =>
        http
          .put<ChatMessageDto>(`/api/conversations/${id}/messages/${seq}`, { body })
          .then((r) => r.data),
      /** Löscht eine Nachricht für alle. Wiederholen ist wirkungslos. */
      deleteMessage: (id: string, seq: number) =>
        http.delete(`/api/conversations/${id}/messages/${seq}`).then(() => undefined),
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
      /** Legt die Unterhaltung ins Archiv oder holt sie zurück. Gilt nur für den Nutzer. */
      archive: (id: string, archived: boolean) =>
        http.put(`/api/conversations/${id}/archive`, { archived }).then(() => undefined),
      /** Heftet oben an oder löst. Höchstens drei, sonst 409. */
      pin: (id: string, pinned: boolean) =>
        http.put(`/api/conversations/${id}/pin`, { pinned }).then(() => undefined),
    },
    search: {
      /** Sucht in Namen und Nachrichten der eigenen Chats. Der Server zeigt nur, was man sehen darf. */
      query: (q: string, type: SearchScope = 'all', signal?: AbortSignal) =>
        http.get<SearchResult>('/api/search', { params: { q, type }, signal }).then((r) => r.data),
    },
    blocks: {
      list: () => http.get<BlockedUser[]>('/api/blocks').then((r) => r.data),
      block: (userId: string) => http.put(`/api/blocks/${userId}`).then(() => undefined),
      unblock: (userId: string) => http.delete(`/api/blocks/${userId}`).then(() => undefined),
    },
    /** Das lokale Postfach der Entwicklung. Auf dem Server nur erreichbar, wenn er es ausdrücklich einschaltet. */
    devMailbox: {
      list: (to?: string) =>
        http
          .get<LocalMail[]>('/api/dev/mailbox', { params: to ? { to } : undefined })
          .then((r) => r.data),
      clear: () => http.delete('/api/dev/mailbox').then(() => undefined),
    },
    moderation: {
      appReports: () => http.get<AppReport[]>('/api/moderation/app-reports').then((r) => r.data),
      decideApp: (reportId: string, action: ModerationDecision, note: string | null) =>
        http
          .post(`/api/moderation/app-reports/${reportId}/decision`, { action, note })
          .then(() => undefined),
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
