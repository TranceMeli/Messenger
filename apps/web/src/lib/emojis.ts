/**
 * Die Auswahl im Emoji-Knopf des Eingabefelds. Bewusst eine überschaubare Liste häufiger Zeichen ohne Zusatzpaket:
 * Jedes Emoji hat einen deutschen und einen englischen Namen, denn Screenreader sprechen Emoji je nach Gerät sehr verschieden aus. Alles
 * andere lässt sich über die Emoji-Tastatur des Systems eintippen (Windows: Win+Punkt).
 */
export interface EmojiGroup {
  id: string
  label: { de: string; en: string }
  /** Ein Zeichen für den Reiter. */
  icon: string
  emojis: { char: string; name: { de: string; en: string } }[]
}

const e = (char: string, de: string, en: string) => ({ char, name: { de, en } })

export const EMOJI_GROUPS: EmojiGroup[] = [
  {
    id: 'faces',
    label: { de: 'Gesichter', en: 'Faces' },
    icon: '😀',
    emojis: [
      e('😀', 'Grinsen', 'Grinning'),
      e('😃', 'Lachen', 'Laughing'),
      e('😄', 'Fröhlich', 'Happy'),
      e('😁', 'Strahlen', 'Beaming'),
      e('😆', 'Kichern', 'Giggling'),
      e('😅', 'Erleichtert', 'Relieved'),
      e('😂', 'Tränen gelacht', 'Tears of joy'),
      e('🙂', 'Lächeln', 'Smiling'),
      e('😉', 'Zwinkern', 'Winking'),
      e('😊', 'Errötet lächelnd', 'Blushing smile'),
      e('😍', 'Herzaugen', 'Heart eyes'),
      e('🥰', 'Verliebt', 'In love'),
      e('😘', 'Kuss', 'Kiss'),
      e('😋', 'Lecker', 'Yummy'),
      e('😎', 'Cool', 'Cool'),
      e('🤔', 'Nachdenklich', 'Thinking'),
      e('😐', 'Neutral', 'Neutral'),
      e('😴', 'Schlafen', 'Sleeping'),
      e('😢', 'Weinen', 'Crying'),
      e('😭', 'Heulen', 'Sobbing'),
      e('😮', 'Staunen', 'Surprised'),
      e('😱', 'Schreck', 'Shocked'),
      e('😡', 'Wütend', 'Angry'),
      e('🥳', 'Feiern', 'Celebrating'),
    ],
  },
  {
    id: 'gestures',
    label: { de: 'Gesten', en: 'Gestures' },
    icon: '👍',
    emojis: [
      e('👍', 'Daumen hoch', 'Thumbs up'),
      e('👎', 'Daumen runter', 'Thumbs down'),
      e('👏', 'Klatschen', 'Clapping'),
      e('🙌', 'Hände hoch', 'Raised hands'),
      e('🙏', 'Bitte, Danke', 'Please, thanks'),
      e('👋', 'Winken', 'Waving'),
      e('🤝', 'Handschlag', 'Handshake'),
      e('💪', 'Stark', 'Strong'),
      e('✌️', 'Frieden', 'Peace'),
      e('🤞', 'Daumen drücken', 'Fingers crossed'),
      e('👌', 'Okay', 'Okay'),
      e('🤷', 'Schulterzucken', 'Shrug'),
      e('🙈', 'Nicht hinsehen', 'See no evil'),
      e('🤦', 'Hand vors Gesicht', 'Facepalm'),
    ],
  },
  {
    id: 'symbols',
    label: { de: 'Herzen und Zeichen', en: 'Hearts and symbols' },
    icon: '❤️',
    emojis: [
      e('❤️', 'Rotes Herz', 'Red heart'),
      e('🧡', 'Oranges Herz', 'Orange heart'),
      e('💛', 'Gelbes Herz', 'Yellow heart'),
      e('💚', 'Grünes Herz', 'Green heart'),
      e('💙', 'Blaues Herz', 'Blue heart'),
      e('💜', 'Lila Herz', 'Purple heart'),
      e('🖤', 'Schwarzes Herz', 'Black heart'),
      e('💔', 'Gebrochenes Herz', 'Broken heart'),
      e('✨', 'Funkeln', 'Sparkles'),
      e('⭐', 'Stern', 'Star'),
      e('🔥', 'Feuer', 'Fire'),
      e('💯', 'Hundert Punkte', 'Hundred points'),
      e('✅', 'Haken', 'Check mark'),
      e('❌', 'Kreuz', 'Cross'),
      e('❓', 'Fragezeichen', 'Question mark'),
      e('❗', 'Ausrufezeichen', 'Exclamation mark'),
    ],
  },
  {
    id: 'things',
    label: { de: 'Alltag und Freizeit', en: 'Everyday and leisure' },
    icon: '🎉',
    emojis: [
      e('🎉', 'Konfetti', 'Party popper'),
      e('🎶', 'Musik', 'Music'),
      e('🎮', 'Spielen', 'Gaming'),
      e('🎨', 'Malen', 'Painting'),
      e('📷', 'Kamera', 'Camera'),
      e('📚', 'Bücher', 'Books'),
      e('☕', 'Kaffee', 'Coffee'),
      e('🍕', 'Pizza', 'Pizza'),
      e('🍰', 'Kuchen', 'Cake'),
      e('🍻', 'Prost', 'Cheers'),
      e('🌞', 'Sonne', 'Sun'),
      e('🌈', 'Regenbogen', 'Rainbow'),
      e('🌸', 'Blume', 'Flower'),
      e('🐶', 'Hund', 'Dog'),
      e('🐱', 'Katze', 'Cat'),
      e('⚽', 'Fußball', 'Football'),
      e('🚀', 'Rakete', 'Rocket'),
      e('💡', 'Idee', 'Idea'),
      e('🎁', 'Geschenk', 'Gift'),
      e('🏆', 'Pokal', 'Trophy'),
    ],
  },
]
