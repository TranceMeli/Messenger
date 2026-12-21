<script setup lang="ts">
import { computed, watch } from 'vue'
import { RouterLink, RouterView, useRoute, useRouter } from 'vue-router'
import { locale } from '@weeoo/i18n'
import { WAvatar, WButton } from '@weeoo/ui'
import BrandMark from '@/components/BrandMark.vue'
import ModerationNotices from '@/components/ModerationNotices.vue'
import LanguageSwitch from '@/components/LanguageSwitch.vue'
import ThemeToggle from '@/components/ThemeToggle.vue'
import { t } from '@/i18n'
import { reconcileLanguage } from '@/lib/language'
import { useAuthStore } from '@/stores/auth'
import { useChatStore } from '@/stores/chat'

const auth = useAuthStore()
const route = useRoute()
const router = useRouter()
const chat = useChatStore()

// Die Echtzeitverbindung steht, solange jemand angemeldet ist.
watch(
  () => auth.isAuthenticated,
  (authenticated) => {
    if (authenticated) {
      void chat.connect()
      // Die im Browser gewählte Sprache gilt auch im Profil (und damit für Meldungen vom Server).
      void reconcileLanguage()
    } else void chat.disconnect()
  },
  { immediate: true },
)

const fullBleed = computed(() => route.meta.fullBleed === true)

// Ungelesene im Tab-Titel, ohne aufdringlich zu sein: „(3) Chats · WeeOo“.
watch(
  [() => route.meta.title, () => chat.totalUnread, locale],
  ([title, unread]) => {
    const base = title ? `${t(title)} · WeeOo` : 'WeeOo'
    document.title = unread > 0 ? `(${unread}) ${base}` : base
  },
  { immediate: true },
)

// Läuft die Sitzung ab (Refresh scheitert), schicken wir den Nutzer zur Anmeldung.
watch(
  () => auth.status,
  (status) => {
    if (status === 'anonymous' && route.meta.requiresAuth) {
      void router.replace({ name: 'login', query: { redirect: route.fullPath, expired: '1' } })
    }
  },
)

async function logout() {
  await auth.logout()
  await router.replace({ name: 'login' })
}

const navLink =
  'inline-flex min-h-11 shrink-0 items-center rounded-md px-3 text-sm font-semibold text-fg-2 hover:bg-surface-2 hover:text-fg'
</script>

<template>
  <a
    href="#main"
    class="sr-only focus:not-sr-only focus:fixed focus:top-2 focus:left-2 focus:z-50 focus:rounded-md focus:bg-primary focus:px-4 focus:py-2 focus:text-on-primary"
  >
    {{ t('common.skipToContent') }}
  </a>

  <div class="flex flex-col" :class="fullBleed ? 'h-dvh' : 'min-h-dvh'">
    <header class="shrink-0 border-b border-divider bg-surface">
      <div class="mx-auto flex max-w-5xl flex-wrap items-center gap-2 px-4 py-2">
        <RouterLink to="/" class="mr-2 inline-flex min-h-11 items-center gap-2.5 rounded-md pr-2">
          <BrandMark />
          <span class="text-xl font-bold tracking-tight text-fg">WeeOo</span>
        </RouterLink>

        <nav
          v-if="auth.isAuthenticated && !route.meta.onboarding"
          class="order-last -mx-4 flex w-[calc(100%+2rem)] items-center gap-1 overflow-x-auto px-4 medium:order-none medium:mx-0 medium:w-auto medium:flex-wrap medium:overflow-visible medium:px-0"
          :aria-label="t('nav.main')"
        >
          <RouterLink
            to="/"
            :class="navLink"
            active-class="!bg-primary-soft !text-fg"
            exact-active-class="!bg-primary-soft !text-fg"
            >{{ t('nav.home') }}</RouterLink
          >
          <RouterLink
            to="/chats"
            :class="navLink"
            active-class="!bg-primary-soft !text-fg"
            :aria-label="
              chat.totalUnread > 0
                ? t('nav.chatsUnread', { count: chat.totalUnread })
                : t('nav.chats')
            "
            data-testid="nav-chats"
          >
            {{ t('nav.chats') }}
            <span
              v-if="chat.totalUnread > 0"
              class="ml-1.5 grid h-5 min-w-5 place-items-center rounded-full bg-primary px-1 text-xs font-bold text-on-primary"
              data-testid="nav-unread"
              aria-hidden="true"
            >
              {{ chat.totalUnread }}
            </span>
          </RouterLink>
          <RouterLink to="/groups" :class="navLink" active-class="!bg-primary-soft !text-fg">{{
            t('nav.groups')
          }}</RouterLink>
          <RouterLink to="/matching" :class="navLink" active-class="!bg-primary-soft !text-fg">{{
            t('nav.matching')
          }}</RouterLink>
          <RouterLink to="/profile" :class="navLink" active-class="!bg-primary-soft !text-fg">{{
            t('nav.profile')
          }}</RouterLink>
          <RouterLink to="/settings" :class="navLink" active-class="!bg-primary-soft !text-fg">{{
            t('nav.settings')
          }}</RouterLink>
          <RouterLink to="/devices" :class="navLink" active-class="!bg-primary-soft !text-fg">{{
            t('nav.devices')
          }}</RouterLink>
          <RouterLink
            v-if="auth.user?.isAppModerator"
            to="/moderation"
            :class="navLink"
            active-class="!bg-primary-soft !text-fg"
            data-testid="nav-moderation"
            >{{ t('nav.moderation') }}</RouterLink
          >
        </nav>

        <div class="ml-auto flex items-center gap-2">
          <LanguageSwitch />
          <ThemeToggle />
          <template v-if="auth.isAuthenticated && auth.user">
            <WAvatar :name="auth.user.displayName" :size="36" />
            <WButton variant="secondary" @click="logout">{{ t('nav.logout') }}</WButton>
          </template>
        </div>
      </div>
    </header>

    <main
      id="main"
      :class="
        fullBleed
          ? 'flex min-h-0 w-full flex-1 flex-col'
          : 'mx-auto w-full max-w-5xl flex-1 px-4 py-8'
      "
    >
      <ModerationNotices
        v-if="auth.isAuthenticated && !route.meta.onboarding"
        :class="fullBleed ? 'm-3' : ''"
      />
      <RouterView />
    </main>
  </div>
</template>
