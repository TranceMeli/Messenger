<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { RouterLink, useRoute } from 'vue-router'
import { toApiProblem } from '@weeoo/api-client'
import { dateFormat } from '@weeoo/i18n'
import type { LocalMail } from '@weeoo/models'
import { WAlert, WBadge, WButton, WCard, WInput } from '@weeoo/ui'
import { t, type MessageKey } from '@/i18n'
import { toFormError } from '@/lib/errors'
import { parseUtc } from '@/lib/time'
import { api } from '@/services/api'

/**
 * Das lokale Postfach (ADR-010). WeeOo hat keinen Mailserver: Bestätigungs- und Reset-Mails liegen hier und lassen sich
 * anklicken. Der Server liefert es nur, wenn er es ausdrücklich einschaltet. Sonst zeigt die Seite, dass es aus ist.
 */
const route = useRoute()
const mails = ref<LocalMail[]>([])
const filter = ref(typeof route.query.to === 'string' ? route.query.to : '')
const loading = ref(true)
const off = ref(false)
const error = ref<string | null>(null)

async function load() {
  error.value = null
  try {
    mails.value = await api.devMailbox.list(filter.value.trim() || undefined)
    off.value = false
  } catch (e) {
    if (toApiProblem(e).status === 404) off.value = true
    else error.value = toFormError(e).message
  } finally {
    loading.value = false
  }
}

async function clear() {
  try {
    await api.devMailbox.clear()
    await load()
  } catch (e) {
    error.value = toFormError(e).message
  }
}

type Part = { text: string; to?: string }

/** Teilt den Text in Wörter und Links. Links zeigen auf diese App und öffnen sich in ihr, egal unter welcher Adresse sie läuft. */
function parts(body: string): Part[] {
  return body
    .split(/(https?:\/\/\S+)/)
    .filter(Boolean)
    .map((piece) => {
      if (!/^https?:\/\//.test(piece)) return { text: piece }
      try {
        const url = new URL(piece)
        return { text: piece, to: `${url.pathname}${url.search}` }
      } catch {
        return { text: piece }
      }
    })
}

const when = (iso: string) =>
  dateFormat({ dateStyle: 'medium', timeStyle: 'medium' }).format(parseUtc(iso))

onMounted(load)
</script>

<template>
  <div class="mx-auto max-w-2xl" data-testid="mailbox">
    <h1 class="mb-1 text-3xl font-bold tracking-tight">{{ t('mailbox.title') }}</h1>
    <p class="mb-6 text-fg-2">{{ t('mailbox.intro') }}</p>

    <p v-if="loading" class="text-fg-2" role="status">{{ t('common.loading') }}</p>
    <WAlert v-else-if="off" data-testid="mailbox-off">{{ t('mailbox.off') }}</WAlert>

    <template v-else>
      <WAlert v-if="error" class="mb-4">{{ error }}</WAlert>
      <form class="mb-4 flex flex-wrap items-end gap-2" @submit.prevent="load">
        <div class="min-w-0 flex-1">
          <WInput v-model="filter" :label="t('mailbox.filter')" type="email" />
        </div>
        <WButton type="submit" variant="secondary" data-testid="mailbox-refresh">{{
          t('mailbox.refresh')
        }}</WButton>
        <WButton variant="ghost" data-testid="mailbox-clear" @click="clear">{{
          t('mailbox.clear')
        }}</WButton>
      </form>

      <p v-if="mails.length === 0" class="text-fg-2" data-testid="mailbox-empty">
        {{ t('mailbox.empty') }}
      </p>
      <ul v-else class="flex flex-col gap-3" data-testid="mails">
        <li v-for="mail in mails" :key="mail.id">
          <WCard :data-testid="`mail-${mail.kind}`">
            <div class="mb-1 flex flex-wrap items-center gap-2">
              <h2 class="min-w-0 flex-1 text-base font-semibold">{{ mail.subject }}</h2>
              <WBadge variant="neutral">{{ t(`mailbox.kind.${mail.kind}` as MessageKey) }}</WBadge>
            </div>
            <p class="mb-3 text-sm text-fg-2">
              {{ t('mailbox.to', { to: mail.to }) }} · {{ when(mail.createdAt) }}
            </p>
            <p class="text-[15px] break-words whitespace-pre-line">
              <template v-for="(part, i) in parts(mail.body)" :key="i"
                ><RouterLink
                  v-if="part.to"
                  :to="part.to"
                  class="font-semibold text-fg underline"
                  data-testid="mail-link"
                  >{{ part.text }}</RouterLink
                ><template v-else>{{ part.text }}</template></template
              >
            </p>
          </WCard>
        </li>
      </ul>
    </template>
  </div>
</template>
