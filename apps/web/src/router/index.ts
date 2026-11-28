import { createRouter, createWebHistory, type RouterHistory } from 'vue-router'
import { useAuthStore } from '@/stores/auth'
import { useMatchingStore } from '@/stores/matching'

declare module 'vue-router' {
  interface RouteMeta {
    requiresAuth?: boolean
    guestOnly?: boolean
    /** Teil des Onboardings: ohne Hauptnavigation, auch für Nutzer mit abgeschlossenem Onboarding erreichbar. */
    onboarding?: boolean
    /** Nutzt die ganze Fensterhöhe und -breite (Chat). */
    fullBleed?: boolean
    title?: string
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
        meta: { requiresAuth: true, title: 'Start' },
      },
      {
        path: '/chats',
        name: 'chats',
        component: () => import('@/views/ChatsView.vue'),
        meta: { requiresAuth: true, fullBleed: true, title: 'Chats' },
      },
      {
        path: '/chat/:id',
        name: 'chat',
        component: () => import('@/views/ChatsView.vue'),
        meta: { requiresAuth: true, fullBleed: true, title: 'Chat' },
      },
      {
        path: '/profile',
        name: 'profile',
        component: () => import('@/views/ProfileView.vue'),
        meta: { requiresAuth: true, title: 'Profil' },
      },
      {
        path: '/settings',
        name: 'settings',
        component: () => import('@/views/SettingsView.vue'),
        meta: { requiresAuth: true, title: 'Einstellungen' },
      },
      {
        path: '/matching',
        name: 'matching-settings',
        component: () => import('@/views/MatchingSettingsView.vue'),
        meta: { requiresAuth: true, title: 'Matching' },
      },
      {
        path: '/groups',
        name: 'groups',
        component: () => import('@/views/GroupsView.vue'),
        meta: { requiresAuth: true, title: 'Meine Gruppen' },
      },
      {
        path: '/groups/:id',
        name: 'group-detail',
        component: () => import('@/views/GroupDetailView.vue'),
        meta: { requiresAuth: true, title: 'Gruppe' },
      },
      {
        path: '/groups/:id/reports',
        name: 'group-reports',
        component: () => import('@/views/GroupReportsView.vue'),
        meta: { requiresAuth: true, title: 'Meldungen' },
      },
      {
        path: '/devices',
        name: 'devices',
        component: () => import('@/views/DevicesView.vue'),
        meta: { requiresAuth: true, title: 'Geräte' },
      },
      {
        path: '/onboarding/interests',
        name: 'onboarding-interests',
        component: () => import('@/views/onboarding/OnboardingInterestsView.vue'),
        meta: { requiresAuth: true, onboarding: true, title: 'Interessen' },
      },
      {
        path: '/onboarding/goals',
        name: 'onboarding-goals',
        component: () => import('@/views/onboarding/OnboardingGoalsView.vue'),
        meta: { requiresAuth: true, onboarding: true, title: 'Ziele' },
      },
      {
        path: '/onboarding/preferences',
        name: 'onboarding-preferences',
        component: () => import('@/views/onboarding/OnboardingPreferencesView.vue'),
        meta: { requiresAuth: true, onboarding: true, title: 'Präferenzen' },
      },
      {
        path: '/login',
        name: 'login',
        component: () => import('@/views/LoginView.vue'),
        meta: { guestOnly: true, title: 'Anmelden' },
      },
      {
        path: '/register',
        name: 'register',
        component: () => import('@/views/RegisterView.vue'),
        meta: { guestOnly: true, title: 'Registrieren' },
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
      if (!matching.onboardingCompleted && !to.meta.onboarding) {
        return { name: 'onboarding-interests' }
      }
    }
    return true
  })

  router.afterEach((to) => {
    document.title = to.meta.title ? `${to.meta.title} · WeeOo` : 'WeeOo'
  })

  return router
}

export const router = createAppRouter()
