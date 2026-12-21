<script setup lang="ts">
import { reactive, ref } from 'vue'
import { RouterLink } from 'vue-router'
import { email as emailRule } from '@weeoo/validation'
import { WAlert, WButton, WCard, WInput } from '@weeoo/ui'
import { t } from '@/i18n'
import { toFormError } from '@/lib/errors'
import { api } from '@/services/api'

const form = reactive({ email: '' })
const emailError = ref<string | null>(null)
const formError = ref<string | null>(null)
const loading = ref(false)
const done = ref(false)

async function submit() {
  formError.value = null
  emailError.value = emailRule(form.email)
  if (emailError.value) return
  loading.value = true
  try {
    // Die Antwort ist immer gleich, egal ob es die Adresse gibt: So lassen sich Konten nicht erraten.
    await api.auth.forgotPassword(form.email.trim())
    done.value = true
  } catch (e) {
    formError.value = toFormError(e).message
  } finally {
    loading.value = false
  }
}
</script>

<template>
  <div class="mx-auto max-w-md" data-testid="forgot-password">
    <template v-if="!done">
      <h1 class="mb-1 text-3xl font-bold tracking-tight">{{ t('forgot.title') }}</h1>
      <p class="mb-6 text-fg-2">{{ t('forgot.intro') }}</p>
      <WCard>
        <form class="flex flex-col gap-4" novalidate @submit.prevent="submit">
          <WAlert v-if="formError">{{ formError }}</WAlert>
          <WInput
            v-model="form.email"
            :label="t('common.email')"
            type="email"
            autocomplete="email"
            :error="emailError"
            required
          />
          <WButton type="submit" block :loading="loading">{{ t('forgot.submit') }}</WButton>
        </form>
      </WCard>
    </template>

    <template v-else>
      <h1 class="mb-1 text-3xl font-bold tracking-tight">{{ t('forgot.doneTitle') }}</h1>
      <p class="mb-4 text-fg-2" role="status" data-testid="forgot-done">
        {{ t('forgot.doneBody') }}
      </p>
      <p class="mb-4 text-sm text-fg-2">{{ t('acct.localHint') }}</p>
      <RouterLink
        :to="{ path: '/dev/mailbox', query: { to: form.email.trim() } }"
        class="inline-flex min-h-11 items-center justify-center rounded-md bg-primary px-4 font-semibold text-on-primary hover:bg-primary-hover"
        data-testid="open-mailbox"
      >
        {{ t('acct.openMailbox') }}
      </RouterLink>
    </template>

    <p class="mt-4 text-center text-sm text-fg-2">
      <RouterLink to="/login" class="font-semibold text-fg underline">{{
        t('acct.backToLogin')
      }}</RouterLink>
    </p>
  </div>
</template>
