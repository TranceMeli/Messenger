<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { RouterLink, useRoute, useRouter } from 'vue-router'
import { toApiProblem } from '@weeoo/api-client'
import type { GroupDetail, GroupMember } from '@weeoo/models'
import { WAlert, WAvatar, WBadge, WButton, WCard, WDialog, WInput, WTextarea } from '@weeoo/ui'
import ReportDialog from '@/components/ReportDialog.vue'
import { toFormError } from '@/lib/errors'
import { formatLastSeen } from '@/lib/time'
import { topicStyle } from '@/lib/topics'
import { api } from '@/services/api'
import { useChatStore } from '@/stores/chat'

const route = useRoute()
const router = useRouter()
const chat = useChatStore()
const groupId = String(route.params.id)

const group = ref<GroupDetail | null>(null)
const loading = ref(true)
const notFound = ref(false)
const error = ref<string | null>(null)
const notice = ref<string | null>(null)
const busyUser = ref<string | null>(null)

const editing = ref(false)
const saving = ref(false)
const name = ref('')
const description = ref('')
const fieldErrors = ref<Record<string, string>>({})

const topic = computed(() => topicStyle(group.value?.topic ?? 'General'))
// Die Oberfläche richtet sich nach den Rechten, die der Server meldet. Er prüft sie bei jedem Aufruf trotzdem selbst.
const canEdit = computed(() => group.value?.permissions.includes('EditGroupInfo') ?? false)
const canViewReports = computed(() => group.value?.permissions.includes('ViewReports') ?? false)
const canManageRoles = computed(() => group.value?.permissions.includes('ManageRoles') ?? false)

const roleLabel: Record<string, string> = {
  Admin: 'Admin',
  Moderator: 'Moderator',
  Member: 'Mitglied',
}

async function load() {
  try {
    group.value = await api.groups.detail(groupId)
  } catch (e) {
    // Für Nicht-Mitglieder antwortet der Server mit 404. Die Seite verrät dann nicht, ob es die Gruppe gibt.
    if (toApiProblem(e).status === 404) {
      notFound.value = true
    } else {
      error.value = toFormError(e).message
    }
  } finally {
    loading.value = false
  }
}

onMounted(async () => {
  await load()
  // Wen ich schon blockiert habe, zeigt die Liste als „Blockiert“. Fehler hier sind nicht schlimm: Dann gibt es den Knopf eben noch einmal.
  try {
    blockedIds.value = new Set((await api.blocks.list()).map((b) => b.userId))
  } catch {
    blockedIds.value = new Set()
  }
})

const blockedIds = ref(new Set<string>())
const reportedIds = ref(new Set<string>())
const reportTarget = ref<GroupMember | null>(null)
const blockTarget = ref<GroupMember | null>(null)
const messaging = ref<string | null>(null)

/** Öffnet die private Unterhaltung mit dem Mitglied. Gibt es sie noch nicht, entsteht sie hier (nur sichtbar für mich, bis ich schreibe). */
async function writeTo(member: GroupMember) {
  messaging.value = member.userId
  error.value = null
  try {
    const id = await chat.startDirect(member.userId)
    await router.push(`/chat/${id}`)
  } catch (e) {
    error.value = toFormError(e).message
  } finally {
    messaging.value = null
  }
}

function onReported() {
  const target = reportTarget.value
  reportTarget.value = null
  if (!target) return
  reportedIds.value = new Set([...reportedIds.value, target.userId])
  error.value = null
  notice.value = `Danke. Deine Meldung zu ${target.displayName} ist bei den Moderatoren angekommen.`
}

async function confirmBlock() {
  const target = blockTarget.value
  blockTarget.value = null
  if (!target) return
  error.value = null
  notice.value = null
  try {
    await api.blocks.block(target.userId)
    blockedIds.value = new Set([...blockedIds.value, target.userId])
    notice.value = `${target.displayName} ist blockiert.`
  } catch (e) {
    error.value = toFormError(e).message
  }
}

function startEditing() {
  name.value = group.value?.name ?? ''
  description.value = group.value?.description ?? ''
  fieldErrors.value = {}
  notice.value = null
  editing.value = true
}

async function save() {
  saving.value = true
  fieldErrors.value = {}
  error.value = null
  try {
    await api.groups.updateInfo(groupId, name.value, description.value.trim() || null)
    await load()
    editing.value = false
    notice.value = 'Gruppeninfo gespeichert.'
  } catch (e) {
    const failure = toFormError(e)
    fieldErrors.value = Object.fromEntries(
      Object.entries(failure.fields).map(([key, value]) => [key.toLowerCase(), value]),
    )
    if (Object.keys(fieldErrors.value).length === 0) error.value = failure.message
  } finally {
    saving.value = false
  }
}

async function changeRole(member: GroupMember, role: 'Member' | 'Moderator') {
  busyUser.value = member.userId
  error.value = null
  notice.value = null
  try {
    await api.groups.setRole(groupId, member.userId, role)
    await load()
    notice.value =
      role === 'Moderator'
        ? `${member.displayName} ist jetzt Moderator.`
        : `${member.displayName} ist wieder Mitglied.`
  } catch (e) {
    error.value = toFormError(e).message
  } finally {
    busyUser.value = null
  }
}

function since(iso: string) {
  return new Date(iso.endsWith('Z') ? iso : `${iso}Z`).toLocaleDateString('de-DE', {
    day: 'numeric',
    month: 'long',
    year: 'numeric',
  })
}
</script>

<template>
  <div class="mx-auto max-w-2xl">
    <RouterLink
      to="/groups"
      class="mb-4 inline-flex min-h-11 items-center text-sm font-semibold underline"
    >
      ← Meine Gruppen
    </RouterLink>

    <p v-if="loading" class="text-fg-2" role="status">Gruppe wird geladen …</p>

    <WAlert v-else-if="notFound" data-testid="not-found">
      Diese Gruppe gibt es für dich nicht. Vielleicht hast du sie verlassen.
    </WAlert>

    <template v-else-if="group">
      <div class="flex items-center gap-3">
        <WAvatar
          :name="group.name"
          shape="rounded"
          :size="64"
          :background="topic.background"
          :foreground="topic.foreground"
        />
        <div class="min-w-0 flex-1">
          <h1 class="text-2xl leading-tight font-bold tracking-tight">{{ group.name }}</h1>
          <p class="text-sm text-fg-2">{{ group.memberCount }} Mitglieder · {{ topic.label }}</p>
        </div>
        <WBadge v-if="group.seeksMembers" variant="info" data-testid="seeks-members"
          >Sucht Mitglieder</WBadge
        >
      </div>

      <WAlert v-if="error" class="mt-4">{{ error }}</WAlert>
      <WAlert v-if="notice" variant="success" class="mt-4">{{ notice }}</WAlert>

      <WCard class="mt-5">
        <form v-if="editing" class="flex flex-col gap-4" novalidate @submit.prevent="save">
          <WInput
            v-model="name"
            label="Name der Gruppe"
            :maxlength="80"
            :error="fieldErrors.name"
          />
          <WTextarea
            v-model="description"
            label="Beschreibung"
            :maxlength="500"
            :rows="4"
            :error="fieldErrors.description"
          />
          <div class="flex gap-2">
            <WButton type="submit" :loading="saving">Speichern</WButton>
            <WButton variant="secondary" :disabled="saving" @click="editing = false"
              >Abbrechen</WButton
            >
          </div>
        </form>

        <template v-else>
          <p v-if="group.description" class="whitespace-pre-line">{{ group.description }}</p>
          <p v-else class="text-fg-2">Noch keine Beschreibung.</p>
          <ul
            v-if="group.interests.length > 0"
            class="mt-3 flex flex-wrap gap-2"
            aria-label="Gemeinsame Interessen"
          >
            <li v-for="interest in group.interests" :key="interest">
              <WBadge>{{ interest }}</WBadge>
            </li>
          </ul>
          <WButton
            v-if="canEdit"
            variant="secondary"
            class="mt-4"
            data-testid="edit-info"
            @click="startEditing"
          >
            Name und Beschreibung ändern
          </WButton>
        </template>
      </WCard>

      <RouterLink
        v-if="canViewReports"
        :to="`/groups/${groupId}/reports`"
        class="mt-4 inline-flex min-h-11 items-center rounded-md border border-line px-4 text-sm font-semibold hover:bg-surface-2"
        data-testid="reports-link"
      >
        Meldungen ansehen
      </RouterLink>

      <h2 class="mt-8 mb-3 text-lg font-semibold">Mitglieder</h2>
      <ul class="flex flex-col gap-3" data-testid="members">
        <li v-for="member in group.members" :key="member.userId">
          <WCard :data-testid="`member-${member.userId}`">
            <div class="flex items-center gap-3">
              <WAvatar :name="member.displayName" :size="44" />
              <div class="min-w-0 flex-1">
                <p class="font-semibold">
                  {{ member.displayName
                  }}<span v-if="member.isMe" class="font-normal text-fg-2"> (Du)</span>
                </p>
                <p class="text-sm text-fg-2">Seit {{ since(member.joinedAt) }} dabei</p>
              </div>
              <WBadge :variant="member.role === 'Member' ? 'neutral' : 'primary'">{{
                roleLabel[member.role]
              }}</WBadge>
            </div>
            <p v-if="member.lastSeenDay" class="mt-1 text-sm text-fg-2" data-testid="last-seen">
              {{ formatLastSeen(member.lastSeenDay) }}
            </p>
            <p v-if="member.bio" class="mt-2 text-[15px]">{{ member.bio }}</p>
            <p v-if="member.language || member.timeZone" class="mt-1 text-sm text-fg-2">
              {{ [member.language, member.timeZone].filter(Boolean).join(' · ') }}
            </p>

            <!-- Melden und Blockieren gibt es für jede andere Person. Sie sind leise: Die betroffene Person erfährt nichts. -->
            <div v-if="!member.isMe" class="mt-3 flex flex-wrap gap-2">
              <WButton
                v-if="!blockedIds.has(member.userId)"
                variant="secondary"
                :loading="messaging === member.userId"
                :aria-label="`${member.displayName} eine Nachricht schreiben`"
                data-testid="write-message"
                @click="writeTo(member)"
              >
                Nachricht schreiben
              </WButton>
              <p
                v-if="blockedIds.has(member.userId)"
                class="flex min-h-11 items-center text-sm text-fg-2"
                data-testid="blocked-note"
              >
                Blockiert
              </p>
              <WButton
                v-else
                variant="ghost"
                :aria-label="`${member.displayName} blockieren`"
                data-testid="block"
                @click="blockTarget = member"
              >
                Blockieren
              </WButton>
              <p
                v-if="reportedIds.has(member.userId)"
                class="flex min-h-11 items-center text-sm text-fg-2"
                data-testid="reported-note"
              >
                Gemeldet
              </p>
              <WButton
                v-else
                variant="ghost"
                :aria-label="`${member.displayName} melden`"
                data-testid="report"
                @click="reportTarget = member"
              >
                Melden
              </WButton>
            </div>

            <!-- Rollen vergibt nur der Admin, und nie an sich selbst oder einen anderen Admin. -->
            <div v-if="canManageRoles && !member.isMe && member.role !== 'Admin'" class="mt-3">
              <WButton
                v-if="member.role === 'Member'"
                variant="secondary"
                :loading="busyUser === member.userId"
                :aria-label="`${member.displayName} zum Moderator ernennen`"
                data-testid="promote"
                @click="changeRole(member, 'Moderator')"
              >
                Zum Moderator ernennen
              </WButton>
              <WButton
                v-else
                variant="secondary"
                :loading="busyUser === member.userId"
                :aria-label="`${member.displayName} die Moderator-Rolle entziehen`"
                data-testid="demote"
                @click="changeRole(member, 'Member')"
              >
                Moderator-Rolle entziehen
              </WButton>
            </div>
          </WCard>
        </li>
      </ul>
    </template>

    <WAlert v-else-if="error">{{ error }}</WAlert>

    <ReportDialog
      v-if="reportTarget"
      :open="true"
      :group-id="groupId"
      :user-id="reportTarget.userId"
      :name="reportTarget.displayName"
      @close="reportTarget = null"
      @reported="onReported"
    />

    <WDialog
      :open="blockTarget !== null"
      :title="`${blockTarget?.displayName ?? ''} blockieren?`"
      @close="blockTarget = null"
    >
      <ul class="list-disc space-y-1.5 pl-5">
        <li>Ihr werdet künftig nie derselben Gruppe zugeordnet.</li>
        <li>Gemeinsame Gruppen bleiben bestehen. Du kannst sie jederzeit verlassen.</li>
        <li>Die Person erfährt nicht, dass du sie blockiert hast.</li>
        <li>Du kannst die Blockade unter „Geräte“ wieder aufheben.</li>
      </ul>
      <template #actions>
        <WButton
          variant="secondary"
          data-autofocus
          data-testid="block-cancel"
          @click="blockTarget = null"
        >
          Abbrechen
        </WButton>
        <WButton variant="danger" data-testid="block-confirm" @click="confirmBlock"
          >Blockieren</WButton
        >
      </template>
    </WDialog>
  </div>
</template>
