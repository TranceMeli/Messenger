import { createRouter, createWebHistory, type RouterHistory } from 'vue-router'
import { t, type MessageKey } from '@/i18n'
import { useAuthStore } from '@/stores/auth'
import { useMatchingStore } from '@/stores/matching'

declare module 'vue-router' {
  interface RouteMeta {
    requiresAuth?: boolean
    guestOnly?: boolean
    /** Teil des Onboardings: ohne Hauptnavigation, auch für Nutzer mit abgeschlossenem Onboarding erreichbar. */
    onboarding?: boolean
    /** Nur für das Moderationsteam der App (ADR-010). Gilt ohne abgeschlossenes Onboarding. */
    appModerator?: boolean
    /** Nutzt die ganze Fensterhöhe und -breite (Chat). */
    fullBleed?: boolean
    title?: MessageKey
  }
}

export function createAppRouter(history: RouterHistory = createWebHistory()) {
  const router = createRouter({
    history,
    routes: [
      {
        path: '/',
        name: 'home',
        component: () => import('@/views/HomeView.vue'),
        meta: { requiresAuth: true, title: 'title.home' },
      },
      {
        path: '/chats',
        name: 'chats',
        component: () => import('@/views/ChatsView.vue'),
        meta: { requiresAuth: true, fullBleed: true, title: 'title.chats' },
      },
      {
        path: '/chat/:id',
        name: 'chat',
        component: () => import('@/views/ChatsView.vue'),
        meta: { requiresAuth: true, fullBleed: true, title: 'title.chat' },
      },
      {
        path: '/profile',
        name: 'profile',
        component: () => import('@/views/ProfileView.vue'),
        meta: { requiresAuth: true, title: 'title.profile' },
      },
      {
        path: '/settings',
        name: 'settings',
        component: () => import('@/views/SettingsView.vue'),
        meta: { requiresAuth: true, title: 'title.settings' },
      },
      {
        path: '/matching',
        name: 'matching-settings',
        component: () => import('@/views/MatchingSettingsView.vue'),
        meta: { requiresAuth: true, title: 'title.matching' },
      },
      {
        path: '/groups',
        name: 'groups',
        component: () => import('@/views/GroupsView.vue'),
        meta: { requiresAuth: true, title: 'title.groups' },
      },
      {
        path: '/groups/:id',
        name: 'group-detail',
        component: () => import('@/views/GroupDetailView.vue'),
        meta: { requiresAuth: true, title: 'title.group' },
      },
      {
        path: '/groups/:id/reports',
        name: 'group-reports',
        component: () => import('@/views/GroupReportsView.vue'),
        meta: { requiresAuth: true, title: 'title.reports' },
      },
      {
        path: '/devices',
        name: 'devices',
        component: () => import('@/views/DevicesView.vue'),
        meta: { requiresAuth: true, title: 'title.devices' },
      },
      {
        path: '/onboarding/interests',
        name: 'onboarding-interests',
        component: () => import('@/views/onboarding/OnboardingInterestsView.vue'),
        meta: { requiresAuth: true, onboarding: true, title: 'title.interests' },
      },
      {
        path: '/onboarding/goals',
        name: 'onboarding-goals',
        component: () => import('@/views/onboarding/OnboardingGoalsView.vue'),
        meta: { requiresAuth: true, onboarding: true, title: 'title.goals' },
      },
      {
        path: '/onboarding/preferences',
        name: 'onboarding-preferences',
        component: () => import('@/views/onboarding/OnboardingPreferencesView.vue'),
        meta: { requiresAuth: true, onboarding: true, title: 'title.preferences' },
      },
      {
        path: '/login',
        name: 'login',
        component: () => import('@/views/LoginView.vue'),
        meta: { guestOnly: true, title: 'title.login' },
      },
      {
        path: '/register',
        name: 'register',
        component: () => import('@/views/RegisterView.vue'),
        meta: { guestOnly: true, title: 'title.register' },
      },
      {
        path: '/check-mail',
        name: 'check-mail',
        component: () => import('@/views/CheckMailView.vue'),
        meta: { title: 'title.checkMail' },
      },
      {
        path: '/confirm-email',
        name: 'confirm-email',
        component: () => import('@/views/ConfirmEmailView.vue'),
        meta: { title: 'title.confirmEmail' },
      },
      {
        path: '/forgot-password',
        name: 'forgot-password',
        component: () => import('@/views/ForgotPasswordView.vue'),
        meta: { guestOnly: true, title: 'title.forgotPassword' },
      },
      {
        path: '/reset-password',
        name: 'reset-password',
        component: () => import('@/views/ResetPasswordView.vue'),
        meta: { title: 'title.resetPassword' },
      },
      {
        // Das lokale Postfach der Entwicklung (ADR-010). Ohne Anmeldung, denn man braucht es vor der ersten Anmeldung.
        path: '/dev/mailbox',
        name: 'dev-mailbox',
        component: () => import('@/views/DevMailboxView.vue'),
        meta: { title: 'title.mailbox' },
      },
      {
        path: '/moderation',
        name: 'app-moderation',
        component: () => import('@/views/AppModerationView.vue'),
        meta: { requiresAuth: true, appModerator: true, title: 'title.appModeration' },
      },
      { path: '/:pathMatch(.*)*', redirect: '/' },
    ],
  })

  router.beforeEach(async (to) => {
    const auth = useAuthStore()
    await auth.initialize()

    if (to.meta.requiresAuth && !auth.isAuthenticated) {
      return { name: 'login', query: to.fullPath === '/' ? {} : { redirect: to.fullPath } }
    }
    if (to.meta.guestOnly && auth.isAuthenticated) {
      return { name: 'home' }
    }

    if (to.meta.appModerator && !auth.user?.isAppModerator) {
      return { name: 'home' }
    }

    if (to.meta.requiresAuth && auth.isAuthenticated) {
      const matching = useMatchingStore()
      try {
        await matching.loadProfile()
      } catch {
        // Ist der Status nicht ladbar, sperren wir den Nutzer nicht aus. Die Seite zeigt ihre eigene Fehlermeldung.
        return true
      }
      // Wer das Onboarding noch nicht abgeschlossen hat, wird dorthin geführt. Umgekehrt bleibt es für
      // Fortgeschrittene erreichbar, damit Interessen später angepasst werden können.
      // Das Moderationsteam kommt auch ohne Onboarding zu seiner Seite (und wird dorthin geführt, statt ins Onboarding).
      if (!matching.onboardingCompleted && !to.meta.onboarding && !to.meta.appModerator) {
        return auth.user?.isAppModerator
          ? { name: 'app-moderation' }
          : { name: 'onboarding-interests' }
      }
    }
    return true
  })

  router.afterEach((to) => {
    document.title = to.meta.title ? `${t(to.meta.title)} · WeeOo` : 'WeeOo'
  })

  return router
}

export const router = createAppRouter()
