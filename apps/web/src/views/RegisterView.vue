<script setup lang="ts">
import { reactive, ref } from 'vue'
import { RouterLink, useRouter } from 'vue-router'
import { PASSWORD_MIN_LENGTH, registerSchema, validate } from '@weeoo/validation'
import { WAlert, WButton, WCard, WInput } from '@weeoo/ui'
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
    await auth.register(form.displayName, form.email, form.password)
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
    <h1 class="mb-1 text-3xl font-bold tracking-tight">Konto erstellen</h1>
    <p class="mb-6 text-fg-2">
      Danach legst du deine Interessen fest. Wir finden passende Gruppen für dich.
    </p>

    <WCard>
      <form class="flex flex-col gap-4" novalidate @submit.prevent="submit">
        <WAlert v-if="formError">{{ formError }}</WAlert>

        <WInput
          v-model="form.displayName"
          label="Anzeigename"
          autocomplete="nickname"
          :error="errors.displayName"
          :maxlength="50"
          required
        />
        <WInput
          v-model="form.email"
          label="E-Mail"
          type="email"
          autocomplete="email"
          :error="errors.email"
          required
        />
        <WInput
          v-model="form.password"
          label="Passwort"
          type="password"
          autocomplete="new-password"
          :hint="`Mindestens ${PASSWORD_MIN_LENGTH} Zeichen mit Groß- und Kleinbuchstaben und einer Ziffer.`"
          :error="errors.password"
          required
        />

        <WButton type="submit" block :loading="loading">Konto erstellen</WButton>
      </form>
    </WCard>

    <p class="mt-4 text-center text-sm text-fg-2">
      Schon registriert?
      <RouterLink to="/login" class="font-semibold text-fg underline">Anmelden</RouterLink>
    </p>
  </div>
</template>
