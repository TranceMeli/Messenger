<script setup lang="ts">
import { onMounted, reactive, ref } from 'vue'
import { BIO_MAX_LENGTH, profileSchema, validate } from '@weeoo/validation'
import { WAlert, WButton, WCard, WInput, WTextarea, WToggle } from '@weeoo/ui'
import { toFormError } from '@/lib/errors'
import { api } from '@/services/api'
import { useAuthStore } from '@/stores/auth'

const auth = useAuthStore()

const LANGUAGES = [
  { value: 'de', label: 'Deutsch' },
  { value: 'en', label: 'English' },
]

const timeZones = (() => {
  const supported = (Intl as unknown as { supportedValuesOf?: (key: string) => string[] })
    .supportedValuesOf
  const all = supported ? supported('timeZone') : []
  return all.length > 0 ? all : ['Europe/Berlin', 'Europe/London', 'UTC']
})()

const form = reactive({
  displayName: '',
  bio: '',
  language: 'de',
  timeZone: 'Europe/Berlin',
  showBio: true,
  showLanguageAndTimeZone: false,
  showLastSeen: false,
})
const email = ref('')
const errors = ref<Partial<Record<'displayName' | 'bio' | 'language' | 'timeZone', string>>>({})
const loading = ref(true)
const saving = ref(false)
const loadError = ref<string | null>(null)
const formError = ref<string | null>(null)
const saved = ref(false)

onMounted(async () => {
  try {
    const profile = await api.profile.getMine()
    email.value = profile.email
    Object.assign(form, {
      displayName: profile.displayName,
      bio: profile.bio ?? '',
      language: profile.language,
      timeZone: profile.timeZone,
      showBio: profile.showBio,
      showLanguageAndTimeZone: profile.showLanguageAndTimeZone,
      showLastSeen: profile.showLastSeen,
    })
  } catch (error) {
    loadError.value = toFormError(error).message
  } finally {
    loading.value = false
  }
})

async function save() {
  saved.value = false
  formError.value = null
  errors.value = validate(form, profileSchema)
  if (Object.keys(errors.value).length > 0) return

  saving.value = true
  try {
    const profile = await api.profile.updateMine({ ...form, bio: form.bio.trim() || null })
    auth.setDisplayName(profile.displayName)
    saved.value = true
  } catch (error) {
    const result = toFormError(error)
    errors.value = {
      displayName: result.fields.displayName,
      bio: result.fields.bio,
      language: result.fields.language,
      timeZone: result.fields.timeZone,
    }
    formError.value = Object.keys(result.fields).length > 0 ? null : result.message
  } finally {
    saving.value = false
  }
}
</script>

<template>
  <div class="mx-auto max-w-2xl">
    <h1 class="mb-1 text-3xl font-bold tracking-tight">Dein Profil</h1>
    <p class="mb-6 text-fg-2">
      Das siehst du und, je nach Einstellung, andere Mitglieder deiner Gruppen.
    </p>

    <p v-if="loading" class="text-fg-2" role="status">Profil wird geladen …</p>
    <WAlert v-else-if="loadError">{{ loadError }}</WAlert>

    <form v-else class="flex flex-col gap-6" novalidate @submit.prevent="save">
      <WCard>
        <div class="flex flex-col gap-4">
          <h2 class="text-lg font-semibold">Grundlegende Angaben</h2>
          <p class="text-sm text-fg-2">Angemeldet als {{ email }}</p>

          <WInput
            v-model="form.displayName"
            label="Anzeigename"
            :error="errors.displayName"
            :maxlength="50"
          />
          <WTextarea
            v-model="form.bio"
            label="Kurzbeschreibung"
            :hint="`${form.bio.length} von ${BIO_MAX_LENGTH} Zeichen`"
            :error="errors.bio"
            :maxlength="BIO_MAX_LENGTH + 20"
          />

          <div class="grid gap-4 sm:grid-cols-2">
            <div class="flex flex-col gap-1.5">
              <label for="language" class="text-sm font-semibold">Sprache</label>
              <select
                id="language"
                v-model="form.language"
                class="min-h-11 rounded-md border border-line bg-surface px-3 text-base text-fg"
              >
                <option v-for="l in LANGUAGES" :key="l.value" :value="l.value">
                  {{ l.label }}
                </option>
              </select>
            </div>
            <div class="flex flex-col gap-1.5">
              <label for="timezone" class="text-sm font-semibold">Zeitzone</label>
              <select
                id="timezone"
                v-model="form.timeZone"
                class="min-h-11 rounded-md border border-line bg-surface px-3 text-base text-fg"
              >
                <option v-for="tz in timeZones" :key="tz" :value="tz">{{ tz }}</option>
              </select>
              <p v-if="errors.timeZone" class="text-sm text-danger-fg">{{ errors.timeZone }}</p>
            </div>
          </div>
        </div>
      </WCard>

      <WCard>
        <h2 class="mb-1 text-lg font-semibold">Was Gruppenmitglieder sehen</h2>
        <p class="mb-2 text-sm text-fg-2">
          Dein Anzeigename ist immer sichtbar. Alles andere entscheidest du.
        </p>
        <div class="divide-y divide-divider">
          <WToggle v-model="form.showBio" label="Kurzbeschreibung" />
          <WToggle v-model="form.showLanguageAndTimeZone" label="Sprache und Zeitzone" />
          <WToggle v-model="form.showLastSeen" label="Zuletzt online" />
        </div>
      </WCard>

      <WAlert v-if="formError">{{ formError }}</WAlert>
      <WAlert v-if="saved" variant="success">Dein Profil wurde gespeichert.</WAlert>

      <div>
        <WButton type="submit" :loading="saving">Speichern</WButton>
      </div>
    </form>
  </div>
</template>
