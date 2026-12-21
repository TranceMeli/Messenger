<script setup lang="ts">
import { reactive, ref } from 'vue'
import { RouterLink, useRouter } from 'vue-router'
import { PASSWORD_MIN_LENGTH, registerSchema, validate } from '@weeoo/validation'
import { WAlert, WButton, WCard, WInput } from '@weeoo/ui'
import { locale, setLocale } from '@weeoo/i18n'
import { t } from '@/i18n'
import { toFormError } from '@/lib/errors'
import { useAuthStore } from '@/stores/auth'

const auth = useAuthStore()
const router = useRouter()

const form = reactive({ displayName: '', email: '', password: '' })
const errors = ref<Partial<Record<'displayName' | 'email' | 'password', string>>>({})
const formError = ref<string | null>(null)
const loading = ref(false)

async function submit() {
  formError.value = null
  errors.value = validate(form, registerSchema)
  if (Object.keys(errors.value).length > 0) return

  loading.value = true
  try {
    // Die Sprache, in der man sich registriert, gilt ab jetzt als gewählt und kommt ins Profil.
    setLocale(locale.value)
    const result = await auth.register(form.displayName, form.email, form.password)
    // Mit Bestätigungspflicht (Vorgabe) gibt es noch keine Sitzung: Erst die Mail im Postfach bestätigen.
    if (result.pending) {
      await router.replace({ name: 'check-mail', query: { email: result.email } })
      return
    }
    await router.replace('/')
  } catch (error) {
    const result = toFormError(error)
    // Feldfehler des Servers (z. B. Passwortregeln) direkt am Feld anzeigen.
    errors.value = {
      displayName: result.fields.displayName,
      email: result.fields.email,
      password: result.fields.password,
    }
    formError.value = Object.keys(result.fields).length > 0 ? null : result.message
  } finally {
    loading.value = false
  }
}
</script>

<template>
  <div class="mx-auto max-w-md">
    <h1 class="mb-1 text-3xl font-bold tracking-tight">{{ t('auth.register.title') }}</h1>
    <p class="mb-6 text-fg-2">
      {{ t('auth.register.intro') }}
    </p>

    <WCard>
      <form class="flex flex-col gap-4" novalidate @submit.prevent="submit">
        <WAlert v-if="formError">{{ formError }}</WAlert>

        <WInput
          v-model="form.displayName"
          :label="t('common.displayName')"
          autocomplete="nickname"
          :error="errors.displayName"
          :maxlength="50"
          required
        />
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
          autocomplete="new-password"
          :hint="t('auth.register.passwordHint', { min: PASSWORD_MIN_LENGTH })"
          :error="errors.password"
          required
        />

        <WButton type="submit" block :loading="loading">{{ t('auth.register.submit') }}</WButton>
      </form>
    </WCard>

    <p class="mt-4 text-center text-sm text-fg-2">
      {{ t('auth.register.haveAccount') }}
      <RouterLink to="/login" class="font-semibold text-fg underline">{{
        t('auth.register.loginLink')
      }}</RouterLink>
    </p>
  </div>
</template>
