/**
 * Die Auswahl im Emoji-Knopf des Eingabefelds. Bewusst eine überschaubare Liste häufiger Zeichen ohne Zusatzpaket:
 * Jedes Emoji hat einen deutschen Namen, denn Screenreader sprechen Emoji je nach Gerät sehr verschieden aus. Alles
 * andere lässt sich über die Emoji-Tastatur des Systems eintippen (Windows: Win+Punkt).
 */
export interface EmojiGroup {
  id: string
  label: string
  /** Ein Zeichen für den Reiter. */
  icon: string
  emojis: { char: string; name: string }[]
}

const e = (char: string, name: string) => ({ char, name })

export const EMOJI_GROUPS: EmojiGroup[] = [
  {
    id: 'faces',
    label: 'Gesichter',
    icon: '😀',
    emojis: [
      e('😀', 'Grinsen'),
      e('😃', 'Lachen'),
      e('😄', 'Fröhlich'),
      e('😁', 'Strahlen'),
      e('😆', 'Kichern'),
      e('😅', 'Erleichtert'),
      e('😂', 'Tränen gelacht'),
      e('🙂', 'Lächeln'),
      e('😉', 'Zwinkern'),
      e('😊', 'Errötet lächelnd'),
      e('😍', 'Herzaugen'),
      e('🥰', 'Verliebt'),
      e('😘', 'Kuss'),
      e('😋', 'Lecker'),
      e('😎', 'Cool'),
      e('🤔', 'Nachdenklich'),
      e('😐', 'Neutral'),
      e('😴', 'Schlafen'),
      e('😢', 'Weinen'),
      e('😭', 'Heulen'),
      e('😮', 'Staunen'),
      e('😱', 'Schreck'),
      e('😡', 'Wütend'),
      e('🥳', 'Feiern'),
    ],
  },
  {
    id: 'gestures',
    label: 'Gesten',
    icon: '👍',
    emojis: [
      e('👍', 'Daumen hoch'),
      e('👎', 'Daumen runter'),
      e('👏', 'Klatschen'),
      e('🙌', 'Hände hoch'),
      e('🙏', 'Bitte, Danke'),
      e('👋', 'Winken'),
      e('🤝', 'Handschlag'),
      e('💪', 'Stark'),
      e('✌️', 'Frieden'),
      e('🤞', 'Daumen drücken'),
      e('👌', 'Okay'),
      e('🤷', 'Schulterzucken'),
      e('🙈', 'Nicht hinsehen'),
      e('🤦', 'Hand vors Gesicht'),
    ],
  },
  {
    id: 'symbols',
    label: 'Herzen und Zeichen',
    icon: '❤️',
    emojis: [
      e('❤️', 'Rotes Herz'),
      e('🧡', 'Oranges Herz'),
      e('💛', 'Gelbes Herz'),
      e('💚', 'Grünes Herz'),
      e('💙', 'Blaues Herz'),
      e('💜', 'Lila Herz'),
      e('🖤', 'Schwarzes Herz'),
      e('💔', 'Gebrochenes Herz'),
      e('✨', 'Funkeln'),
      e('⭐', 'Stern'),
      e('🔥', 'Feuer'),
      e('💯', 'Hundert Punkte'),
      e('✅', 'Haken'),
      e('❌', 'Kreuz'),
      e('❓', 'Fragezeichen'),
      e('❗', 'Ausrufezeichen'),
    ],
  },
  {
    id: 'things',
    label: 'Alltag und Freizeit',
    icon: '🎉',
    emojis: [
      e('🎉', 'Konfetti'),
      e('🎶', 'Musik'),
      e('🎮', 'Spielen'),
      e('🎨', 'Malen'),
      e('📷', 'Kamera'),
      e('📚', 'Bücher'),
      e('☕', 'Kaffee'),
      e('🍕', 'Pizza'),
      e('🍰', 'Kuchen'),
      e('🍻', 'Prost'),
      e('🌞', 'Sonne'),
      e('🌈', 'Regenbogen'),
      e('🌸', 'Blume'),
      e('🐶', 'Hund'),
      e('🐱', 'Katze'),
      e('⚽', 'Fußball'),
      e('🚀', 'Rakete'),
      e('💡', 'Idee'),
      e('🎁', 'Geschenk'),
      e('🏆', 'Pokal'),
    ],
  },
]
