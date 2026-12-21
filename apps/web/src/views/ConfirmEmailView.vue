<script setup lang="ts">
import { onMounted, reactive, ref } from 'vue'
import { RouterLink, useRoute } from 'vue-router'
import { email as emailRule } from '@weeoo/validation'
import { WAlert, WButton, WCard, WInput } from '@weeoo/ui'
import { t } from '@/i18n'
import { toFormError } from '@/lib/errors'
import { api } from '@/services/api'

// Ziel des Links aus der Bestätigungsmail: /confirm-email?userId=…&token=…
const route = useRoute()
const state = ref<'working' | 'done' | 'failed'>('working')

const form = reactive({ email: '' })
const emailError = ref<string | null>(null)
const resending = ref(false)
const resent = ref(false)
const error = ref<string | null>(null)

onMounted(async () => {
  const userId = typeof route.query.userId === 'string' ? route.query.userId : ''
  const token = typeof route.query.token === 'string' ? route.query.token : ''
  if (!userId || !token) {
    state.value = 'failed'
    return
  }
  try {
    await api.auth.confirmEmail(userId, token)
    state.value = 'done'
  } catch {
    state.value = 'failed'
  }
})

async function resend() {
  emailError.value = emailRule(form.email)
  if (emailError.value) return
  resending.value = true
  resent.value = false
  error.value = null
  try {
    await api.auth.resendConfirmation(form.email.trim())
    resent.value = true
  } catch (e) {
    error.value = toFormError(e).message
  } finally {
    resending.value = false
  }
}
</script>

<template>
  <div class="mx-auto max-w-md" data-testid="confirm-email">
    <p v-if="state === 'working'" class="text-fg-2" role="status">{{ t('confirm.working') }}</p>

    <template v-else-if="state === 'done'">
      <h1 class="mb-1 text-3xl font-bold tracking-tight">{{ t('confirm.doneTitle') }}</h1>
      <p class="mb-6 text-fg-2">{{ t('confirm.doneBody') }}</p>
      <RouterLink
        to="/login"
        class="inline-flex min-h-11 items-center justify-center rounded-md bg-primary px-4 font-semibold text-on-primary hover:bg-primary-hover"
        data-testid="to-login"
        >{{ t('acct.backToLogin') }}</RouterLink
      >
    </template>

    <template v-else>
      <h1 class="mb-1 text-3xl font-bold tracking-tight">{{ t('confirm.failTitle') }}</h1>
      <p class="mb-6 text-fg-2">{{ t('confirm.failBody') }}</p>
      <WCard>
        <form class="flex flex-col gap-4" novalidate @submit.prevent="resend">
          <WAlert v-if="error">{{ error }}</WAlert>
          <WAlert v-if="resent" variant="success" role="status">{{ t('acct.resent') }}</WAlert>
          <WInput
            v-model="form.email"
            :label="t('common.email')"
            type="email"
            autocomplete="email"
            :error="emailError"
            required
          />
          <WButton type="submit" block :loading="resending">{{ t('confirm.newLink') }}</WButton>
        </form>
      </WCard>
    </template>
  </div>
</template>
