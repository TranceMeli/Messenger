/** Gemeinsame Datentypen zwischen Frontend und API. Spiegeln die DTOs aus `Messenger.Application`. */

export type DevicePlatform = 'Web' | 'Desktop' | 'Android' | 'Ios'

export interface User {
  id: string
  email: string
  displayName: string
}

export interface AuthResponse {
  accessToken: string
  /** Lebensdauer des Access Tokens in Sekunden. */
  expiresIn: number
  user: User
  deviceId: string
  /** Nur bei nativen Clients. Das Web nutzt den HttpOnly-Cookie und bekommt hier nie einen Wert. */
  refreshToken?: string | null
}

export interface RegisterRequest {
  email: string
  password: string
  displayName: string
  platform: DevicePlatform
  deviceIdentifier: string
  deviceName?: string
}

export interface LoginRequest {
  email: string
  password: string
  platform: DevicePlatform
  deviceIdentifier: string
  deviceName?: string
}

export interface Profile {
  userId: string
  email: string
  displayName: string
  bio: string | null
  avatarUrl: string | null
  language: string
  timeZone: string
  showBio: boolean
  showLanguageAndTimeZone: boolean
  showLastSeen: boolean
}

export type UpdateProfileRequest = Pick<
  Profile,
  | 'displayName'
  | 'bio'
  | 'language'
  | 'timeZone'
  | 'showBio'
  | 'showLanguageAndTimeZone'
  | 'showLastSeen'
>

export interface Device {
  id: string
  platform: string
  name: string
  createdAt: string
  lastSeenAt: string
  isCurrent: boolean
}

// --- Matching ---------------------------------------------------------------

export interface InterestItem {
  id: number
  key: string
  name: string
}

export interface InterestCategory {
  id: number
  key: string
  name: string
  interests: InterestItem[]
}

export interface Goal {
  id: number
  key: string
  name: string
  description: string
}

export type MatchingMode =
  'Combined' | 'InterestsOnly' | 'GoalsOnly' | 'Complementary' | 'Discovery'
export type GroupSizePreference = 'Small' | 'Medium' | 'Large'
export type OpennessLevel = 'Low' | 'Medium' | 'High'
export type ConversationIntensity = 'Quiet' | 'Normal' | 'Lively'
export type ActivityTime = 'Morning' | 'Afternoon' | 'Evening' | 'Weekend'

export interface MatchingPreferences {
  mode: MatchingMode
  groupSize: GroupSizePreference
  openness: OpennessLevel
  intensity: ConversationIntensity
  activityTimes: ActivityTime[]
  allowAssignments: boolean
}

export interface MatchingProfile {
  interestIds: number[]
  goalIds: number[]
  preferences: MatchingPreferences
  onboardingCompleted: boolean
}

export type MatchingState = 'NeedsOnboarding' | 'Waiting' | 'InGroup'

export interface MatchingStatus {
  state: MatchingState
  /** Seit wann der Nutzer wartet (UTC, ohne Zeitzonen-Suffix). */
  waitingSince: string | null
  /** Wann der Matching-Job zuletzt gelaufen ist. `null`, wenn seit dem Serverstart noch kein Lauf stattfand. */
  lastCheckedAt: string | null
  groupCount: number
}

export interface MatchReason {
  /** z. B. `shared_interests`. Das Frontend macht daraus einen Satz. */
  code: string
  items: string[]
}

export type GroupTopic =
  'General' | 'Technology' | 'Creativity' | 'Gaming' | 'Learning' | 'Leisure' | 'Projects' | 'Sport'

export interface GroupSummary {
  id: string
  name: string
  topic: GroupTopic
  status: string
  memberCount: number
  role: 'Member' | 'Moderator' | 'Admin'
  isMuted: boolean
  joinedAt: string
  interests: string[]
  reasons: MatchReason[]
}

/** RFC-7807-Antwort der API (ProblemDetails), inklusive optionaler Feldfehler. */
export interface ApiProblem {
  status?: number
  title?: string
  code?: string
  errors?: Record<string, string[]>
}
