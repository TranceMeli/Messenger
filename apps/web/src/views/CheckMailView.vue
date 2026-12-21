<script setup lang="ts">
import { ref } from 'vue'
import { RouterLink, useRoute } from 'vue-router'
import { WAlert, WButton, WCard } from '@weeoo/ui'
import { t } from '@/i18n'
import { toFormError } from '@/lib/errors'
import { api } from '@/services/api'

// Nach der Registrierung: Die Bestätigungsmail liegt im (lokalen) Postfach. Es gibt keinen Mailserver (ADR-010).
const route = useRoute()
const email = typeof route.query.email === 'string' ? route.query.email : ''

const sending = ref(false)
const sent = ref(false)
const error = ref<string | null>(null)

async function resend() {
  sending.value = true
  sent.value = false
  error.value = null
  try {
    await api.auth.resendConfirmation(email)
    sent.value = true
  } catch (e) {
    error.value = toFormError(e).message
  } finally {
    sending.value = false
  }
}
</script>

<template>
  <div class="mx-auto max-w-md" data-testid="check-mail">
    <h1 class="mb-1 text-3xl font-bold tracking-tight">{{ t('check.title') }}</h1>
    <p class="mb-6 text-fg-2">{{ t('check.body', { email }) }}</p>

    <WCard>
      <div class="flex flex-col gap-4">
        <p class="text-sm text-fg-2">{{ t('acct.localHint') }}</p>
        <RouterLink
          :to="{ path: '/dev/mailbox', query: { to: email } }"
          class="inline-flex min-h-11 items-center justify-center rounded-md bg-primary px-4 font-semibold text-on-primary hover:bg-primary-hover"
          data-testid="open-mailbox"
        >
          {{ t('acct.openMailbox') }}
        </RouterLink>
        <WAlert v-if="error">{{ error }}</WAlert>
        <WAlert v-if="sent" variant="success" role="status">{{ t('acct.resent') }}</WAlert>
        <WButton variant="secondary" :loading="sending" data-testid="resend" @click="resend">{{
          t('acct.resend')
        }}</WButton>
      </div>
    </WCard>

    <p class="mt-4 text-center text-sm text-fg-2">
      <RouterLink to="/login" class="font-semibold text-fg underline">{{
        t('acct.backToLogin')
      }}</RouterLink>
    </p>
  </div>
</template>
