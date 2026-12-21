<script setup lang="ts">
import { reactive, ref } from 'vue'
import { RouterLink, useRoute, useRouter } from 'vue-router'
import { loginSchema, validate } from '@weeoo/validation'
import { WAlert, WButton, WCard, WInput } from '@weeoo/ui'
import { t } from '@/i18n'
import { toFormError } from '@/lib/errors'
import { api } from '@/services/api'
import { useAuthStore } from '@/stores/auth'

const auth = useAuthStore()
const router = useRouter()
const route = useRoute()

const form = reactive({ email: '', password: '' })
const errors = ref<Partial<Record<'email' | 'password', string>>>({})
const formError = ref<string | null>(null)
const notConfirmed = ref(false)
const resent = ref(false)
const loading = ref(false)

const expired = route.query.expired === '1'

async function resend() {
  try {
    await api.auth.resendConfirmation(form.email.trim())
    resent.value = true
  } catch (error) {
    formError.value = toFormError(error).message
  }
}

async function submit() {
  formError.value = null
  notConfirmed.value = false
  resent.value = false
  errors.value = validate(form, loginSchema)
  if (Object.keys(errors.value).length > 0) return

  loading.value = true
  try {
    await auth.login(form.email, form.password)
    const target = typeof route.query.redirect === 'string' ? route.query.redirect : '/'
    // Nur interne Pfade zulassen, damit der Redirect nicht für Phishing missbraucht werden kann.
    await router.replace(target.startsWith('/') && !target.startsWith('//') ? target : '/')
  } catch (error) {
    const result = toFormError(error)
    formError.value = result.message
    // Die Adresse ist noch nicht bestätigt: Wer das Passwort kennt, darf die Mail erneut anfordern.
    notConfirmed.value = result.code === 'EmailNotConfirmed'
  } finally {
    loading.value = false
  }
}
</script>

<template>
  <div class="mx-auto max-w-md">
    <h1 class="mb-1 text-3xl font-bold tracking-tight">{{ t('auth.login.title') }}</h1>
    <p class="mb-6 text-fg-2">{{ t('auth.login.intro') }}</p>

    <WCard>
      <form class="flex flex-col gap-4" novalidate @submit.prevent="submit">
        <WAlert v-if="expired" variant="info">{{ t('auth.login.expired') }}</WAlert>
        <WAlert v-if="formError">{{ formError }}</WAlert>
        <div v-if="notConfirmed" class="flex flex-col gap-2" data-testid="not-confirmed">
          <WAlert v-if="resent" variant="success" role="status">{{ t('acct.resent') }}</WAlert>
          <WButton variant="secondary" data-testid="resend-confirmation" @click="resend">{{
            t('acct.notConfirmedResend')
          }}</WButton>
          <RouterLink
            :to="{ path: '/dev/mailbox', query: { to: form.email.trim() } }"
            class="text-center text-sm font-semibold text-fg underline"
            >{{ t('acct.openMailbox') }}</RouterLink
          >
        </div>

        <WInput
          v-model="form.email"
          :label="t('common.email')"
          type="email"
          autocomplete="email"
          :error="errors.email"
          required
        />
        <WInput
          v-model="form.password"
          :label="t('common.password')"
          type="password"
          autocomplete="current-password"
          :error="errors.password"
          required
        />

        <WButton type="submit" block :loading="loading">{{ t('auth.login.submit') }}</WButton>
        <RouterLink
          to="/forgot-password"
          class="text-center text-sm font-semibold text-fg underline"
          data-testid="forgot-link"
          >{{ t('acct.forgotLink') }}</RouterLink
        >
      </form>
    </WCard>

    <p class="mt-4 text-center text-sm text-fg-2">
      {{ t('auth.login.noAccount') }}
      <RouterLink to="/register" class="font-semibold text-fg underline">{{
        t('auth.login.registerLink')
      }}</RouterLink>
    </p>
  </div>
</template>
