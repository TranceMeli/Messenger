<script setup lang="ts">
import { watch } from 'vue'
import { RouterLink, RouterView, useRoute, useRouter } from 'vue-router'
import { WAvatar, WButton } from '@weeoo/ui'
import BrandMark from '@/components/BrandMark.vue'
import ThemeToggle from '@/components/ThemeToggle.vue'
import { useAuthStore } from '@/stores/auth'

const auth = useAuthStore()
const route = useRoute()
const router = useRouter()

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
  'inline-flex min-h-11 items-center rounded-md px-3 text-sm font-semibold text-fg-2 hover:bg-surface-2 hover:text-fg'
</script>

<template>
  <a
    href="#main"
    class="sr-only focus:not-sr-only focus:fixed focus:top-2 focus:left-2 focus:z-50 focus:rounded-md focus:bg-primary focus:px-4 focus:py-2 focus:text-on-primary"
  >
    Zum Inhalt springen
  </a>

  <header class="border-b border-divider bg-surface">
    <div class="mx-auto flex max-w-5xl flex-wrap items-center gap-2 px-4 py-2">
      <RouterLink to="/" class="mr-2 inline-flex min-h-11 items-center gap-2.5 rounded-md pr-2">
        <BrandMark />
        <span class="text-xl font-bold tracking-tight text-fg">WeeOo</span>
      </RouterLink>

      <nav
        v-if="auth.isAuthenticated && !route.meta.onboarding"
        class="flex flex-wrap items-center gap-1"
        aria-label="Hauptnavigation"
      >
        <RouterLink
          to="/"
          :class="navLink"
          active-class="!bg-primary-soft !text-fg"
          exact-active-class="!bg-primary-soft !text-fg"
          >Start</RouterLink
        >
        <RouterLink to="/groups" :class="navLink" active-class="!bg-primary-soft !text-fg"
          >Gruppen</RouterLink
        >
        <RouterLink to="/profile" :class="navLink" active-class="!bg-primary-soft !text-fg"
          >Profil</RouterLink
        >
        <RouterLink to="/devices" :class="navLink" active-class="!bg-primary-soft !text-fg"
          >Geräte</RouterLink
        >
      </nav>

      <div class="ml-auto flex items-center gap-2">
        <ThemeToggle />
        <template v-if="auth.isAuthenticated && auth.user">
          <WAvatar :name="auth.user.displayName" :size="36" />
          <WButton variant="secondary" @click="logout">Abmelden</WButton>
        </template>
      </div>
    </div>
  </header>

  <main id="main" class="mx-auto w-full max-w-5xl px-4 py-8">
    <RouterView />
  </main>
</template>
