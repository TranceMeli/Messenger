<script setup lang="ts">
import { reactive, ref } from 'vue'
import { RouterLink, useRoute } from 'vue-router'
import { PASSWORD_MIN_LENGTH, password as passwordRule } from '@weeoo/validation'
import { toApiProblem } from '@weeoo/api-client'
import { WAlert, WButton, WCard, WInput } from '@weeoo/ui'
import { t } from '@/i18n'
import { toFormError } from '@/lib/errors'
import { api } from '@/services/api'

// Ziel des Links aus der Mail zum Zurücksetzen: /reset-password?userId=…&token=…
const route = useRoute()
const userId = typeof route.query.userId === 'string' ? route.query.userId : ''
const token = typeof route.query.token === 'string' ? route.query.token : ''

const form = reactive({ password: '' })
const passwordError = ref<string | null>(null)
const formError = ref<string | null>(null)
const loading = ref(false)
const state = ref<'form' | 'done' | 'failed'>(userId && token ? 'form' : 'failed')

async function submit() {
  formError.value = null
  passwordError.value = passwordRule(form.password)
  if (passwordError.value) return
  loading.value = true
  try {
    await api.auth.resetPassword(userId, token, form.password)
    state.value = 'done'
  } catch (e) {
    const problem = toApiProblem(e)
    const fields = toFormError(e).fields
    if (fields.newPassword) {
      // Die Regeln des Servers für das Passwort: Der Link bleibt gültig, man darf es noch einmal versuchen.
      passwordError.value = fields.newPassword
    } else if (problem.status === 400) {
      state.value = 'failed'
    } else {
      formError.value = toFormError(e).message
    }
  } finally {
    loading.value = false
  }
}
</script>

<template>
  <div class="mx-auto max-w-md" data-testid="reset-password">
    <template v-if="state === 'form'">
      <h1 class="mb-1 text-3xl font-bold tracking-tight">{{ t('reset.title') }}</h1>
      <p class="mb-6 text-fg-2">{{ t('reset.intro') }}</p>
      <WCard>
        <form class="flex flex-col gap-4" novalidate @submit.prevent="submit">
          <WAlert v-if="formError">{{ formError }}</WAlert>
          <WInput
            v-model="form.password"
            :label="t('reset.newPassword')"
            type="password"
            autocomplete="new-password"
            :hint="t('auth.register.passwordHint', { min: PASSWORD_MIN_LENGTH })"
            :error="passwordError"
            required
          />
          <WButton type="submit" block :loading="loading">{{ t('reset.submit') }}</WButton>
        </form>
      </WCard>
    </template>

    <template v-else-if="state === 'done'">
      <h1 class="mb-1 text-3xl font-bold tracking-tight">{{ t('reset.doneTitle') }}</h1>
      <p class="mb-6 text-fg-2" role="status">{{ t('reset.doneBody') }}</p>
      <RouterLink
        to="/login"
        class="inline-flex min-h-11 items-center justify-center rounded-md bg-primary px-4 font-semibold text-on-primary hover:bg-primary-hover"
        data-testid="to-login"
        >{{ t('acct.backToLogin') }}</RouterLink
      >
    </template>

    <template v-else>
      <h1 class="mb-1 text-3xl font-bold tracking-tight">{{ t('reset.failTitle') }}</h1>
      <p class="mb-6 text-fg-2">{{ t('reset.failBody') }}</p>
      <RouterLink
        to="/forgot-password"
        class="inline-flex min-h-11 items-center justify-center rounded-md bg-primary px-4 font-semibold text-on-primary hover:bg-primary-hover"
        data-testid="new-link"
        >{{ t('reset.newLink') }}</RouterLink
      >
    </template>
  </div>
</template>
