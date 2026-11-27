import { AxiosError, CanceledError } from 'axios'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { createMemoryHistory, createRouter } from 'vue-router'
import type { Attachment, ChatMessageDto, ConversationSummary } from '@weeoo/models'

const mocks = vi.hoisted(() => ({
  messages: vi.fn(),
  send: vi.fn(),
  sendAttachment: vi.fn(),
  attachment: vi.fn(),
  list: vi.fn(),
}))

vi.mock('@/services/api', () => ({
  api: {
    chat: {
      messages: mocks.messages,
      list: mocks.list,
      send: mocks.send,
      sendAttachment: mocks.sendAttachment,
      attachment: mocks.attachment,
      read: vi.fn().mockResolvedValue(undefined),
    },
    blocks: { list: vi.fn() },
  },
  apiClient: { refresh: vi.fn() },
}))
vi.mock('@weeoo/signalr-client', () => ({
  createChatConnection: () => ({
    start: vi.fn(),
    stop: vi.fn(),
    typing: vi.fn(),
    delivered: vi.fn(),
  }),
}))

import AttachmentView from './AttachmentView.vue'
import ChatPane from './ChatPane.vue'
import Composer from './Composer.vue'
import ConversationRow from './ConversationRow.vue'
import ImageViewer from './ImageViewer.vue'
import LocalBubble from './LocalBubble.vue'
import MessageBubble from './MessageBubble.vue'
import {
  checkFile,
  extensionOf,
  formatBytes,
  kindOfFile,
  MAX_ATTACHMENT_BYTES,
  typeLabel,
} from '@/lib/attachments'
import { quoteOf, type LocalMessage } from '@/lib/chatFormat'
import { clearMediaCache, forgetAttachment, loadAttachmentUrl } from '@/lib/mediaCache'
import { useAuthStore } from '@/stores/auth'
import { useChatStore } from '@/stores/chat'

// jsdom kennt keine Adressen im Speicher. Jede Datei bekommt eine eigene, damit sich Freigaben prüfen lassen.
let urlCounter = 0
const created: string[] = []
const revoked: string[] = []
beforeEach(() => {
  urlCounter = 0
  created.length = 0
  revoked.length = 0
  URL.createObjectURL = vi.fn(() => {
    const url = `blob:test/${++urlCounter}`
    created.push(url)
    return url
  })
  URL.revokeObjectURL = vi.fn((url: string) => void revoked.push(url))
})
afterEach(() => clearMediaCache())

const attachment = (overrides: Partial<Attachment> = {}): Attachment => ({
  fileName: 'Strand.png',
  contentType: 'image/png',
  kind: 'Image',
  sizeBytes: 123_456,
  width: 800,
  height: 600,
  hasThumbnail: true,
  ...overrides,
})

const message = (overrides: Partial<ChatMessageDto> = {}): ChatMessageDto => ({
  id: 'm1',
  conversationId: 'c1',
  seq: 1,
  senderId: 'u2',
  senderName: 'Ben',
  body: '',
  createdAt: new Date(Date.now() - 120_000).toISOString().replace('Z', ''),
  isMine: false,
  senderBlockedByMe: false,
  clientMessageId: null,
  status: null,
  readCount: null,
  recipientCount: null,
  ...overrides,
})

const summary = (overrides: Partial<ConversationSummary> = {}): ConversationSummary => ({
  id: 'c1',
  type: 'Group',
  title: 'Zeichnen & Musik',
  groupId: 'g1',
  otherUserId: null,
  topic: 'Creativity',
  lastMessage: null,
  unreadCount: 0,
  isMuted: false,
  canWrite: true,
  isQuiet: false,
  activityAt: '2026-11-26T09:00:00',
  lastReadSeq: 0,
  sharedGroupName: null,
  ...overrides,
})

const problem = (status: number, title = 'Fehler') =>
  new AxiosError('x', 'ERR', undefined, undefined, { status, data: { title } } as never)

const file = (name = 'Strand.png', size = 1000, type = 'image/png') =>
  new File([new Uint8Array(Math.min(size, 16))], name, { type, lastModified: 0 }) as File & {
    size: number
  }

/** Eine Datei mit angegebener Größe, ohne den Speicher zu füllen. */
function sized(name: string, size: number, type = 'application/pdf'): File {
  const f = new File(['x'], name, { type })
  Object.defineProperty(f, 'size', { value: size })
  return f
}

// ------------------------------------------------------------------------------------------------------------

describe('attachment helpers', () => {
  it('formats sizes the German way', () => {
    expect(formatBytes(12)).toBe('12 Byte')
    expect(formatBytes(2048)).toBe('2 KB')
    expect(formatBytes(1_500_000)).toBe('1,4 MB')
    expect(formatBytes(MAX_ATTACHMENT_BYTES)).toBe('10 MB')
  })

  it('knows images from other files by extension, whatever the case', () => {
    expect(kindOfFile({ name: 'a.PNG' })).toBe('Image')
    expect(kindOfFile({ name: 'a.jpeg' })).toBe('Image')
    expect(kindOfFile({ name: 'plan.pdf' })).toBe('File')
    expect(extensionOf('archiv.tar.gz')).toBe('gz')
    expect(extensionOf('ohneendung')).toBe('ohneendung')
  })

  it.each([
    [sized('ok.pdf', 1000), null],
    [sized('ok.PNG', MAX_ATTACHMENT_BYTES), null],
    [sized('gross.pdf', MAX_ATTACHMENT_BYTES + 1), 'Zu groß. Erlaubt sind bis zu 10 MB.'],
    [sized('leer.pdf', 0), 'Die Datei ist leer.'],
    [sized('programm.exe', 1000), 'Dieser Dateityp ist nicht erlaubt.'],
    [sized('skript.js', 1000), 'Dieser Dateityp ist nicht erlaubt.'],
    [sized('seite.html', 1000), 'Dieser Dateityp ist nicht erlaubt.'],
    [sized('bild.svg', 1000), 'Dieser Dateityp ist nicht erlaubt.'],
  ])('checks %j before uploading', (f, expected) => {
    expect(checkFile(f)).toBe(expected)
  })

  it('names file types for the line under the file name', () => {
    expect(typeLabel('application/pdf')).toBe('PDF')
    expect(
      typeLabel('application/vnd.openxmlformats-officedocument.wordprocessingml.document'),
    ).toBe('Word')
    expect(typeLabel('application/vnd.openxmlformats-officedocument.spreadsheetml.sheet')).toBe(
      'Excel',
    )
    expect(typeLabel('text/csv; charset=utf-8')).toBe('CSV')
    expect(typeLabel('text/plain; charset=utf-8')).toBe('Text')
    expect(typeLabel('application/x-seltsam', 'daten.bin')).toBe('BIN')
  })

  it('quotes a photo or a document without text by what it is', () => {
    expect(quoteOf(message({ attachment: attachment() })).text).toBe('Foto')
    expect(
      quoteOf(message({ attachment: attachment({ kind: 'File', fileName: 'Plan.pdf' }) })).text,
    ).toBe('Plan.pdf')
    expect(quoteOf(message({ body: 'Mit Text', attachment: attachment() })).text).toBe('Mit Text')
  })
})

describe('media cache', () => {
  beforeEach(() => {
    mocks.attachment.mockReset()
    mocks.attachment.mockImplementation(() => Promise.resolve(new Blob(['x'])))
  })

  it('loads a file once with the login and reuses the address', async () => {
    const first = await loadAttachmentUrl('c1', 1, true)
    const second = await loadAttachmentUrl('c1', 1, true)

    expect(first).toBe(second)
    expect(mocks.attachment).toHaveBeenCalledTimes(1)
    expect(mocks.attachment).toHaveBeenCalledWith('c1', 1, true)
  })

  it('keeps thumbnail and original apart', async () => {
    await loadAttachmentUrl('c1', 1, true)
    await loadAttachmentUrl('c1', 1, false)

    expect(mocks.attachment).toHaveBeenCalledTimes(2)
  })

  it('does not remember a failure, so a later try can succeed', async () => {
    mocks.attachment.mockRejectedValueOnce(problem(500))

    await expect(loadAttachmentUrl('c1', 1, false)).rejects.toBeTruthy()
    await expect(loadAttachmentUrl('c1', 1, false)).resolves.toMatch(/^blob:/)
  })

  it('shares one request between callers that ask at the same time', async () => {
    await Promise.all([loadAttachmentUrl('c1', 1, false), loadAttachmentUrl('c1', 1, false)])

    expect(mocks.attachment).toHaveBeenCalledTimes(1)
  })

  it('releases both versions of a deleted message', async () => {
    const thumb = await loadAttachmentUrl('c1', 1, true)
    const full = await loadAttachmentUrl('c1', 1, false)

    forgetAttachment('c1', 1)
    await flushPromises()

    expect(revoked).toEqual(expect.arrayContaining([thumb, full]))
    await loadAttachmentUrl('c1', 1, true)
    expect(mocks.attachment).toHaveBeenCalledTimes(3)
  })

  it('releases everything on logout', async () => {
    await loadAttachmentUrl('c1', 1, true)
    await loadAttachmentUrl('c1', 2, true)

    clearMediaCache()
    await flushPromises()

    expect(revoked).toHaveLength(2)
  })

  it('keeps only the most recently used sixty files in memory', async () => {
    for (let seq = 1; seq <= 61; seq++) await loadAttachmentUrl('c1', seq, true)
    await flushPromises()

    expect(revoked).toHaveLength(1)
    expect(revoked[0]).toBe(created[0])
  })
})

// ------------------------------------------------------------------------------------------------------------

describe('attachment view', () => {
  beforeEach(() => {
    mocks.attachment.mockReset()
    mocks.attachment.mockImplementation(() => Promise.resolve(new Blob(['x'])))
  })

  const mountView = (a: Attachment) =>
    mount(AttachmentView, { props: { conversationId: 'c1', seq: 4, attachment: a } })

  it('reserves the space of an image while it loads, so nothing jumps', async () => {
    let finish!: (b: Blob) => void
    mocks.attachment.mockReturnValueOnce(new Promise<Blob>((r) => (finish = r)))
    const wrapper = mountView(attachment({ width: 480, height: 240 }))

    const placeholder = wrapper.get('[data-testid="attachment-loading"]')
    expect(placeholder.attributes('style')).toContain('width: 240px')
    expect(placeholder.attributes('style')).toContain('height: 120px')
    finish(new Blob(['x']))
    await flushPromises()
    expect(wrapper.find('[data-testid="attachment-loading"]').exists()).toBe(false)
  })

  it('shows the thumbnail with the file name as alternative text and opens the viewer on tap', async () => {
    const wrapper = mountView(attachment())
    await flushPromises()

    expect(mocks.attachment).toHaveBeenCalledWith('c1', 4, true)
    expect(wrapper.get('img').attributes('alt')).toBe('Strand.png')
    await wrapper.get('[data-testid="attachment-open"]').trigger('click')
    expect(wrapper.emitted('open')).toEqual([[4]])
  })

  it('fits large images into the frame and never enlarges small ones', async () => {
    const large = mountView(attachment({ width: 4000, height: 3000 }))
    const small = mountView(attachment({ width: 100, height: 80 }))
    await flushPromises()

    expect(large.get('[data-testid="attachment-open"]').attributes('style')).toContain(
      'width: 240px',
    )
    expect(small.get('[data-testid="attachment-open"]').attributes('style')).toContain(
      'width: 100px',
    )
  })

  it('says when the image cannot be loaded and offers another try', async () => {
    mocks.attachment.mockRejectedValueOnce(problem(500))
    const wrapper = mountView(attachment())
    await flushPromises()

    expect(wrapper.get('[data-testid="attachment-failed"]').text()).toContain(
      'Bild konnte nicht geladen werden',
    )
    await wrapper.get('[data-testid="attachment-retry"]').trigger('click')
    await flushPromises()

    expect(wrapper.find('img').exists()).toBe(true)
  })

  it('shows a document as a line with name, size and type, and does not load it', () => {
    const wrapper = mountView(
      attachment({
        kind: 'File',
        fileName: 'Plan.pdf',
        contentType: 'application/pdf',
        sizeBytes: 1_500_000,
        hasThumbnail: false,
        width: null,
        height: null,
      }),
    )

    expect(wrapper.text()).toContain('Plan.pdf')
    expect(wrapper.text()).toContain('1,4 MB · PDF')
    expect(mocks.attachment).not.toHaveBeenCalled()
    expect(wrapper.get('[data-testid="attachment-download"]').attributes('aria-label')).toBe(
      'Plan.pdf herunterladen',
    )
  })

  it('downloads a document with the login and shows an error when that fails', async () => {
    const click = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => undefined)
    const wrapper = mountView(
      attachment({
        kind: 'File',
        fileName: 'Plan.pdf',
        contentType: 'application/pdf',
        hasThumbnail: false,
      }),
    )

    await wrapper.get('[data-testid="attachment-download"]').trigger('click')
    await flushPromises()
    expect(mocks.attachment).toHaveBeenCalledWith('c1', 4, false)
    expect(click).toHaveBeenCalled()

    clearMediaCache()
    mocks.attachment.mockRejectedValueOnce(problem(404, 'Nachricht nicht gefunden.'))
    await wrapper.get('[data-testid="attachment-download"]').trigger('click')
    await flushPromises()
    expect(wrapper.get('[data-testid="download-error"]').text()).toContain('nicht gefunden')
    click.mockRestore()
  })
})

describe('image viewer', () => {
  beforeEach(() => {
    mocks.attachment.mockReset()
    mocks.attachment.mockImplementation(() => Promise.resolve(new Blob(['x'])))
  })

  const mountViewer = (props: Record<string, unknown> = {}) =>
    mount(ImageViewer, {
      props: { open: true, conversationId: 'c1', seq: 4, fileName: 'Strand.png', ...props },
      attachTo: document.body,
    })

  it('shows the original, not the thumbnail, with name, sender and caption', async () => {
    const wrapper = mountViewer({ caption: 'Urlaub 2026', meta: 'Ben · 09:22' })
    await flushPromises()

    expect(mocks.attachment).toHaveBeenCalledWith('c1', 4, false)
    expect(wrapper.get('[data-testid="viewer-image"]').attributes('alt')).toBe('Strand.png')
    expect(wrapper.get('[data-testid="image-viewer"]').attributes('aria-modal')).toBe('true')
    expect(wrapper.text()).toContain('Ben · 09:22')
    expect(wrapper.get('[data-testid="viewer-caption"]').text()).toBe('Urlaub 2026')
    wrapper.unmount()
  })

  it('moves the focus into the dialog and closes with Escape, the button and a tap beside the image', async () => {
    const wrapper = mountViewer()
    await flushPromises()

    expect(document.activeElement).toBe(wrapper.get('[data-testid="viewer-close"]').element)
    await wrapper.get('[data-testid="image-viewer"]').trigger('keydown', { key: 'Escape' })
    await wrapper.get('[data-testid="viewer-close"]').trigger('click')
    await wrapper.get('[data-testid="image-viewer"] > div:nth-of-type(2)').trigger('click')
    expect(wrapper.emitted('close')).toHaveLength(3)
    wrapper.unmount()
  })

  it('keeps Tab inside the dialog', async () => {
    const wrapper = mountViewer()
    await flushPromises()
    const close = wrapper.get('[data-testid="viewer-close"]').element as HTMLElement
    const download = wrapper.get('[data-testid="viewer-download"]').element as HTMLElement

    download.focus()
    await wrapper.get('[data-testid="image-viewer"]').trigger('keydown', { key: 'Tab' })
    expect(document.activeElement).toBe(close)
    await wrapper
      .get('[data-testid="image-viewer"]')
      .trigger('keydown', { key: 'Tab', shiftKey: true })
    expect(document.activeElement).toBe(download)
    wrapper.unmount()
  })

  it('shows the reason when the image cannot be loaded', async () => {
    mocks.attachment.mockRejectedValueOnce(problem(404, 'Nachricht nicht gefunden.'))
    const wrapper = mountViewer({ seq: 9 })
    await flushPromises()

    expect(wrapper.get('[role="alert"]').text()).toContain('nicht gefunden')
    wrapper.unmount()
  })

  it('renders nothing while closed', () => {
    const wrapper = mountViewer({ open: false, seq: null })

    expect(wrapper.find('[data-testid="image-viewer"]').exists()).toBe(false)
    wrapper.unmount()
  })
})

// ------------------------------------------------------------------------------------------------------------

describe('local bubble: uploads', () => {
  const local = (overrides: Partial<LocalMessage> = {}): LocalMessage => ({
    id: 'l1',
    body: '',
    createdAt: '2026-11-26T09:00:00',
    state: 'pending',
    file: file('Plan.pdf'),
    progress: 40,
    attachment: { name: 'Plan.pdf', size: 1_500_000, kind: 'File' },
    ...overrides,
  })

  it('shows the file, a progress bar with its value, and a cancel button while uploading', async () => {
    const wrapper = mount(LocalBubble, { props: { message: local() } })

    expect(wrapper.text()).toContain('Plan.pdf')
    expect(wrapper.text()).toContain('1,4 MB')
    const bar = wrapper.get('[role="progressbar"]')
    expect(bar.attributes('aria-valuenow')).toBe('40')
    expect(wrapper.text()).toContain('Wird hochgeladen · 40 %')
    await wrapper.get('[data-testid="cancel-upload"]').trigger('click')
    expect(wrapper.emitted('cancel')).toHaveLength(1)
  })

  it('shows the picture preview while an image uploads', () => {
    const wrapper = mount(LocalBubble, {
      props: {
        message: local({
          attachment: { name: 'a.png', size: 10, kind: 'Image', previewUrl: 'blob:test/9' },
        }),
      },
    })

    expect(wrapper.get('img').attributes('src')).toBe('blob:test/9')
  })

  it('falls back to the file line when the preview is not a picture after all', async () => {
    const wrapper = mount(LocalBubble, {
      props: {
        message: local({
          state: 'failed',
          error: 'x',
          retryable: false,
          attachment: { name: 'urlaub.jpg', size: 16, kind: 'Image', previewUrl: 'blob:test/9' },
        }),
      },
    })

    expect(wrapper.find('[data-testid="local-preview"]').exists()).toBe(true)
    expect(wrapper.text()).not.toContain('urlaub.jpg')
    await wrapper.get('[data-testid="local-preview"]').trigger('error')

    expect(wrapper.find('[data-testid="local-preview"]').exists()).toBe(false)
    expect(wrapper.text()).toContain('urlaub.jpg')
    expect(wrapper.text()).toContain('16 Byte')
  })

  it('offers a new try for a connection error', async () => {
    const wrapper = mount(LocalBubble, {
      props: { message: local({ state: 'failed', error: 'Keine Verbindung.', retryable: true }) },
    })

    expect(wrapper.get('[data-testid="local-error"]').text()).toBe('Keine Verbindung.')
    await wrapper.get('[data-testid="retry"]').trigger('click')
    expect(wrapper.emitted('retry')).toHaveLength(1)
    expect(wrapper.find('[data-testid="replace"]').exists()).toBe(false)
  })

  it('offers another file instead of a pointless retry when the file itself is the problem', async () => {
    const wrapper = mount(LocalBubble, {
      props: {
        message: local({
          state: 'failed',
          error: 'Zu groß. Erlaubt sind bis zu 10 MB.',
          retryable: false,
        }),
      },
    })

    expect(wrapper.find('[data-testid="retry"]').exists()).toBe(false)
    await wrapper.get('[data-testid="replace"]').trigger('click')
    expect(wrapper.emitted('replace')).toHaveLength(1)
    await wrapper.get('[data-testid="discard"]').trigger('click')
    expect(wrapper.emitted('discard')).toHaveLength(1)
  })

  it('shows no progress bar once the upload failed', () => {
    const wrapper = mount(LocalBubble, {
      props: { message: local({ state: 'failed', error: 'x', retryable: true }) },
    })

    expect(wrapper.find('[role="progressbar"]').exists()).toBe(false)
  })
})

// ------------------------------------------------------------------------------------------------------------

describe('message bubble: file', () => {
  const props = { showName: true, showAvatar: true, group: true, canInteract: true }

  beforeEach(() => {
    mocks.attachment.mockReset()
    mocks.attachment.mockImplementation(() => Promise.resolve(new Blob(['x'])))
  })

  it('shows the file above the caption and no empty text line without a caption', async () => {
    const withCaption = mount(MessageBubble, {
      props: { ...props, message: message({ body: 'Schau mal', attachment: attachment() }) },
    })
    const without = mount(MessageBubble, {
      props: { ...props, message: message({ attachment: attachment() }) },
    })
    await flushPromises()

    expect(withCaption.find('[data-testid="attachment-image"]').exists()).toBe(true)
    expect(withCaption.text()).toContain('Schau mal')
    expect(without.findAll('p').filter((p) => p.text() === '')).toHaveLength(0)
  })

  it('passes a tap on the image on with its number', async () => {
    const wrapper = mount(MessageBubble, {
      props: { ...props, message: message({ seq: 6, attachment: attachment() }) },
    })
    await flushPromises()

    await wrapper.get('[data-testid="attachment-open"]').trigger('click')

    expect(wrapper.emitted('openImage')).toEqual([[6]])
  })

  it('shows files on own messages too', async () => {
    const wrapper = mount(MessageBubble, {
      props: {
        ...props,
        message: message({
          isMine: true,
          status: 'Sent',
          attachment: attachment({
            kind: 'File',
            fileName: 'Plan.pdf',
            contentType: 'application/pdf',
            hasThumbnail: false,
          }),
        }),
      },
    })

    expect(wrapper.get('[data-testid="attachment-file"]').text()).toContain('Plan.pdf')
  })
})

describe('conversation row: file preview', () => {
  const row = (last: Record<string, unknown>) => {
    const router = createRouter({
      history: createMemoryHistory(),
      routes: [{ path: '/:p(.*)*', component: { template: '<p />' } }],
    })
    return mount(ConversationRow, {
      props: {
        active: false,
        conversation: summary({
          lastMessage: {
            seq: 1,
            body: '',
            senderId: 'u2',
            senderName: 'Ben',
            isMine: false,
            senderBlockedByMe: false,
            createdAt: '2026-11-26T09:00:00',
            status: null,
            ...last,
          },
        }),
      },
      global: { plugins: [router, createPinia()] },
    })
  }

  it('says Foto or Datei, with the caption behind it when there is one', () => {
    expect(row({ attachmentKind: 'Image' }).text()).toContain('Ben: Foto')
    expect(row({ attachmentKind: 'File' }).text()).toContain('Ben: Datei')
    expect(row({ attachmentKind: 'Image', body: 'Schau mal' }).text()).toContain(
      'Ben: Foto: Schau mal',
    )
  })
})

// ------------------------------------------------------------------------------------------------------------

describe('composer: attach', () => {
  const mountComposer = (props: Record<string, unknown> = {}) =>
    mount(Composer, { props: { conversationId: 'c1', ...props }, attachTo: document.body })

  it('opens a menu with the two ways to choose and the limits, and closes with Escape', async () => {
    const wrapper = mountComposer()

    await wrapper.get('[data-testid="attach"]').trigger('click')
    await flushPromises()

    expect(wrapper.get('[role="menu"]').text()).toContain('Foto wählen')
    expect(wrapper.get('[role="menu"]').text()).toContain('Datei wählen')
    expect(wrapper.get('[role="menu"]').text()).toContain('Bis 10 MB')
    expect(document.activeElement).toBe(wrapper.get('[data-testid="attach-image"]').element)
    await wrapper.get('[role="menu"]').trigger('keydown', { key: 'Escape' })
    expect(wrapper.find('[role="menu"]').exists()).toBe(false)
    expect(document.activeElement).toBe(wrapper.get('[data-testid="attach"]').element)
    wrapper.unmount()
  })

  it('limits the choice to images for „Foto“ and to the allowed types for „Datei“', () => {
    const wrapper = mountComposer()

    expect(wrapper.get('[data-testid="image-input"]').attributes('accept')).toBe(
      '.jpg,.jpeg,.png,.gif,.webp',
    )
    expect(wrapper.get('[data-testid="file-input"]').attributes('accept')).toContain('.pdf')
    expect(wrapper.get('[data-testid="file-input"]').attributes('accept')).not.toContain('.exe')
    wrapper.unmount()
  })

  it('opens the system dialog for the chosen way', async () => {
    const wrapper = mountComposer()
    const imageClick = vi.spyOn(
      wrapper.get('[data-testid="image-input"]').element as HTMLInputElement,
      'click',
    )

    await wrapper.get('[data-testid="attach"]').trigger('click')
    await wrapper.get('[data-testid="attach-image"]').trigger('click')

    expect(imageClick).toHaveBeenCalled()
    expect(wrapper.find('[role="menu"]').exists()).toBe(false)
    wrapper.unmount()
  })

  it('sends the chosen file with the typed text as caption and empties the field', async () => {
    const wrapper = mountComposer()
    await wrapper.get('textarea').setValue('  Schau mal  ')
    const chosen = file('Strand.png')
    const input = wrapper.get('[data-testid="image-input"]')
    Object.defineProperty(input.element, 'files', { value: [chosen], configurable: true })

    await input.trigger('change')

    expect(wrapper.emitted('attach')).toEqual([[chosen, 'Schau mal']])
    expect((wrapper.get('textarea').element as HTMLTextAreaElement).value).toBe('')
    wrapper.unmount()
  })

  it('lets the same file be chosen again afterwards', async () => {
    const wrapper = mountComposer()
    const input = wrapper.get('[data-testid="file-input"]')
    Object.defineProperty(input.element, 'files', {
      value: [file('a.pdf', 10, 'application/pdf')],
      configurable: true,
    })
    Object.defineProperty(input.element, 'value', { value: 'C:\\fakepath\\a.pdf', writable: true })

    await input.trigger('change')

    expect((input.element as HTMLInputElement).value).toBe('')
    wrapper.unmount()
  })

  it('treats a pasted image like a chosen one and leaves pasted text alone', async () => {
    const wrapper = mountComposer()
    const pasted = file('image.png')

    const withImage = new Event('paste', { bubbles: true, cancelable: true }) as ClipboardEvent
    Object.defineProperty(withImage, 'clipboardData', { value: { files: [pasted] } })
    wrapper.get('textarea').element.dispatchEvent(withImage)
    const textOnly = new Event('paste', { bubbles: true, cancelable: true }) as ClipboardEvent
    Object.defineProperty(textOnly, 'clipboardData', { value: { files: [] } })
    wrapper.get('textarea').element.dispatchEvent(textOnly)

    expect(withImage.defaultPrevented).toBe(true)
    expect(textOnly.defaultPrevented).toBe(false)
    expect(wrapper.emitted('attach')).toEqual([[pasted, '']])
    wrapper.unmount()
  })

  it('offers no attach button while editing a message', () => {
    const wrapper = mountComposer({ editing: { seq: 1, text: 'Alt' } })

    expect(wrapper.find('[data-testid="attach"]').exists()).toBe(false)
    wrapper.unmount()
  })
})

// ------------------------------------------------------------------------------------------------------------

describe('chat store: sending files', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    mocks.attachment.mockImplementation(() => Promise.resolve(new Blob(['x'])))
  })

  async function setupStore(messages: ChatMessageDto[] = []) {
    setActivePinia(createPinia())
    useAuthStore().applyAuth({
      accessToken: 't',
      expiresIn: 900,
      user: { id: 'me', email: 'a@b.de', displayName: 'Ich' },
      deviceId: 'd',
    })
    mocks.list.mockResolvedValue({ conversations: [summary()], totalUnread: 0 })
    mocks.messages.mockResolvedValue({ messages, hasMore: false, lastSeq: messages.length })
    const chat = useChatStore()
    await chat.loadList()
    await chat.openConversation('c1')
    return chat
  }

  it('shows the file at once with a preview, uploads it and replaces it by the saved message', async () => {
    const chat = await setupStore()
    mocks.sendAttachment.mockResolvedValue(
      message({
        seq: 1,
        isMine: true,
        status: 'Sent',
        body: 'Schau mal',
        attachment: attachment(),
        clientMessageId: 'x',
      }),
    )

    const sending = chat.sendAttachment('c1', file('Strand.png'), '  Schau mal ')

    const pending = chat.thread('c1').pending[0]!
    expect(pending).toMatchObject({
      state: 'pending',
      body: 'Schau mal',
      attachment: {
        name: 'Strand.png',
        kind: 'Image',
        previewUrl: expect.stringMatching(/^blob:/),
      },
    })
    await sending
    expect(mocks.sendAttachment).toHaveBeenCalledWith(
      'c1',
      pending.id,
      expect.any(File),
      expect.objectContaining({ caption: 'Schau mal' }),
    )
    expect(chat.thread('c1').pending).toHaveLength(0)
    expect(chat.thread('c1').messages[0]!.attachment?.fileName).toBe('Strand.png')
    expect(revoked).toContain(pending.attachment!.previewUrl)
    expect(chat.summary('c1')?.lastMessage?.attachmentKind).toBe('Image')
  })

  it('sends the reply together with the file', async () => {
    const chat = await setupStore([message({ id: 'orig' })])
    mocks.sendAttachment.mockResolvedValue(
      message({ seq: 2, isMine: true, status: 'Sent', attachment: attachment() }),
    )

    await chat.sendAttachment('c1', file(), '', quoteOf(message({ id: 'orig', body: 'Frage' })))

    expect(mocks.sendAttachment).toHaveBeenCalledWith(
      'c1',
      expect.any(String),
      expect.any(File),
      expect.objectContaining({ replyToMessageId: 'orig' }),
    )
  })

  it('reports upload progress on the pending message', async () => {
    const chat = await setupStore()
    let report!: (n: number) => void
    mocks.sendAttachment.mockImplementation(
      (_i: string, _c: string, _f: File, options: { onProgress: (n: number) => void }) => {
        report = options.onProgress
        return new Promise(() => undefined)
      },
    )

    void chat.sendAttachment('c1', file('Plan.pdf', 1000, 'application/pdf'))
    await flushPromises()
    report(55)

    expect(chat.thread('c1').pending[0]!.progress).toBe(55)
  })

  it.each([
    [sized('gross.pdf', MAX_ATTACHMENT_BYTES + 1), 'Zu groß. Erlaubt sind bis zu 10 MB.'],
    [sized('programm.exe', 100), 'Dieser Dateityp ist nicht erlaubt.'],
  ])('refuses %j without uploading and offers another file', async (bad, text) => {
    const chat = await setupStore()

    await chat.sendAttachment('c1', bad)

    expect(mocks.sendAttachment).not.toHaveBeenCalled()
    expect(chat.thread('c1').pending[0]).toMatchObject({
      state: 'failed',
      error: text,
      retryable: false,
    })
  })

  it('keeps the file for a retry after a connection error and sends it again with the same id', async () => {
    const chat = await setupStore()
    mocks.sendAttachment.mockRejectedValueOnce(new AxiosError('Network Error', 'ERR_NETWORK'))
    await chat.sendAttachment('c1', file('Plan.pdf', 1000, 'application/pdf'))
    const failed = chat.thread('c1').pending[0]!
    expect(failed).toMatchObject({ state: 'failed', retryable: true })
    mocks.sendAttachment.mockResolvedValue(
      message({
        seq: 1,
        isMine: true,
        status: 'Sent',
        attachment: attachment({ kind: 'File' }),
        clientMessageId: failed.id,
      }),
    )

    await chat.retry('c1', failed.id)

    expect(mocks.sendAttachment).toHaveBeenLastCalledWith(
      'c1',
      failed.id,
      failed.file,
      expect.anything(),
    )
    expect(chat.thread('c1').pending).toHaveLength(0)
  })

  it.each([
    [413, 'irgendwas', 'Zu groß. Erlaubt sind bis zu 10 MB.', false],
    [
      400,
      'Dieser Dateityp ist nicht erlaubt. Erlaubt sind Bilder, PDF, Text, CSV und Office-Dokumente.',
      'Dieser Dateityp ist nicht erlaubt. Erlaubt sind Bilder, PDF, Text, CSV und Office-Dokumente.',
      false,
    ],
    [403, 'x', 'In dieser Unterhaltung kannst du nichts mehr senden.', false],
    [429, 'x', 'Du sendest zu schnell. Bitte warte einen Moment.', true],
  ])('explains a %i answer of the server', async (status, title, text, retryable) => {
    const chat = await setupStore()
    mocks.sendAttachment.mockRejectedValue(problem(status, title))

    await chat.sendAttachment('c1', file('Plan.pdf', 1000, 'application/pdf'))

    expect(chat.thread('c1').pending[0]).toMatchObject({ state: 'failed', error: text, retryable })
  })

  it('removes a cancelled upload without an error message', async () => {
    const chat = await setupStore()
    mocks.sendAttachment.mockImplementation(
      (_i: string, _c: string, _f: File, options: { signal: AbortSignal }) =>
        new Promise((_resolve, reject) =>
          options.signal.addEventListener('abort', () => reject(new CanceledError('abgebrochen'))),
        ),
    )
    void chat.sendAttachment('c1', file('Plan.pdf', 1000, 'application/pdf'))
    await flushPromises()
    const id = chat.thread('c1').pending[0]!.id

    chat.cancelUpload('c1', id)
    await flushPromises()

    expect(chat.thread('c1').pending).toHaveLength(0)
  })

  it('cancelling a failed message simply removes it', async () => {
    const chat = await setupStore()
    await chat.sendAttachment('c1', sized('programm.exe', 100))
    const id = chat.thread('c1').pending[0]!.id

    chat.cancelUpload('c1', id)

    expect(chat.thread('c1').pending).toHaveLength(0)
  })

  it('picks up a file message that arrived while away by catching up over REST', async () => {
    const chat = await setupStore([message({ seq: 1 })])
    mocks.messages.mockResolvedValueOnce({
      messages: [message({ id: 'm2', seq: 2, attachment: attachment() })],
      hasMore: false,
      lastSeq: 2,
    })
    await chat.catchUp('c1')

    expect(chat.thread('c1').messages[1]!.attachment?.fileName).toBe('Strand.png')
  })

  it('forgets the file of a message that gets deleted', async () => {
    const chat = await setupStore([message({ seq: 1, attachment: attachment() })])
    await loadAttachmentUrl('c1', 1, true)

    const { api } = await import('@/services/api')
    ;(api.chat as unknown as { deleteMessage: () => Promise<void> }).deleteMessage = vi
      .fn()
      .mockResolvedValue(undefined)
    await chat.deleteMessage('c1', 1)
    await flushPromises()

    expect(chat.thread('c1').messages[0]!.attachment).toBeNull()
    expect(revoked).toHaveLength(1)
  })
})

// ------------------------------------------------------------------------------------------------------------

describe('chat view: files', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    mocks.attachment.mockImplementation(() => Promise.resolve(new Blob(['x'])))
    Element.prototype.scrollIntoView = vi.fn()
  })

  async function mountPane(conversation: ConversationSummary, messages: ChatMessageDto[]) {
    const pinia = createPinia()
    setActivePinia(pinia)
    useAuthStore().applyAuth({
      accessToken: 't',
      expiresIn: 900,
      user: { id: 'me', email: 'a@b.de', displayName: 'Ich' },
      deviceId: 'd',
    })
    mocks.messages.mockResolvedValue({ messages, hasMore: false, lastSeq: messages.length })
    const router = createRouter({
      history: createMemoryHistory(),
      routes: [{ path: '/:p(.*)*', component: { template: '<p />' } }],
    })
    await router.push('/chat/c1')
    await router.isReady()
    const chat = useChatStore()
    chat.conversations = [conversation]
    chat.listLoaded = true
    const wrapper = mount(ChatPane, {
      props: { conversationId: 'c1' },
      global: { plugins: [pinia, router] },
      attachTo: document.body,
    })
    await flushPromises()
    return { wrapper, chat }
  }

  it('sends a chosen file with the typed text and shows it in the chat', async () => {
    mocks.sendAttachment.mockResolvedValue(
      message({
        seq: 1,
        isMine: true,
        status: 'Sent',
        body: 'Schau mal',
        attachment: attachment(),
        clientMessageId: 'x',
      }),
    )
    const { wrapper } = await mountPane(summary(), [])
    await wrapper.get('textarea').setValue('Schau mal')
    const input = wrapper.get('[data-testid="image-input"]')
    Object.defineProperty(input.element, 'files', {
      value: [file('Strand.png')],
      configurable: true,
    })

    await input.trigger('change')
    await flushPromises()

    expect(mocks.sendAttachment).toHaveBeenCalledWith(
      'c1',
      expect.any(String),
      expect.any(File),
      expect.objectContaining({ caption: 'Schau mal' }),
    )
    expect(wrapper.find('[data-testid="attachment-image"]').exists()).toBe(true)
    wrapper.unmount()
  })

  it('opens the image viewer with the original and closes it again', async () => {
    const { wrapper } = await mountPane(summary(), [
      message({ body: 'Urlaub 2026', attachment: attachment() }),
    ])

    await wrapper.get('[data-testid="attachment-open"]').trigger('click')
    await flushPromises()

    expect(document.body.querySelector('[data-testid="image-viewer"]')).not.toBeNull()
    expect(document.body.querySelector('[data-testid="viewer-caption"]')?.textContent).toBe(
      'Urlaub 2026',
    )
    expect(mocks.attachment).toHaveBeenCalledWith('c1', 1, false)
    ;(document.body.querySelector('[data-testid="viewer-close"]') as HTMLElement).click()
    await flushPromises()
    expect(document.body.querySelector('[data-testid="image-viewer"]')).toBeNull()
    wrapper.unmount()
  })

  it('replaces a refused file: the message disappears and the file dialog opens', async () => {
    const { wrapper } = await mountPane(summary(), [])
    const fileInput = wrapper.get('[data-testid="file-input"]').element as HTMLInputElement
    const open = vi.spyOn(fileInput, 'click')
    const input = wrapper.get('[data-testid="file-input"]')
    Object.defineProperty(input.element, 'files', {
      value: [sized('programm.exe', 100)],
      configurable: true,
    })
    await input.trigger('change')
    await flushPromises()
    expect(wrapper.get('[data-testid="local-error"]').text()).toBe(
      'Dieser Dateityp ist nicht erlaubt.',
    )

    await wrapper.get('[data-testid="replace"]').trigger('click')

    expect(wrapper.find('[data-testid="local-failed"]').exists()).toBe(false)
    expect(open).toHaveBeenCalled()
    wrapper.unmount()
  })

  it('offers no attach button in a read-only chat', async () => {
    const { wrapper } = await mountPane(summary({ canWrite: false }), [message({ body: 'Hallo' })])

    expect(wrapper.find('[data-testid="attach"]').exists()).toBe(false)
    wrapper.unmount()
  })

  it('attaches the reply to a file too and clears the reply bar', async () => {
    mocks.sendAttachment.mockResolvedValue(
      message({
        seq: 2,
        isMine: true,
        status: 'Sent',
        attachment: attachment(),
        clientMessageId: 'x',
      }),
    )
    const { wrapper } = await mountPane(summary(), [message({ body: 'Hast du den Plan?' })])
    await wrapper.get('[data-testid="message-1"] [data-testid="message-menu"]').trigger('click')
    await wrapper.get('[data-testid="message-1"] [data-testid="menu-reply"]').trigger('click')
    await flushPromises()
    const input = wrapper.get('[data-testid="file-input"]')
    Object.defineProperty(input.element, 'files', {
      value: [sized('Plan.pdf', 100)],
      configurable: true,
    })

    await input.trigger('change')
    await flushPromises()

    expect(mocks.sendAttachment).toHaveBeenCalledWith(
      'c1',
      expect.any(String),
      expect.any(File),
      expect.objectContaining({ replyToMessageId: 'm1' }),
    )
    expect(wrapper.find('[data-testid="reply-bar"]').exists()).toBe(false)
    wrapper.unmount()
  })
})
