/** Highlight colours of the site. The names are the ones the API accepts; the tones are in globals.css (`data-accent`). */
export const ACCENTS = [
  { value: "green", label: "Verde" },
  { value: "blue", label: "Azul" },
  { value: "indigo", label: "Índigo" },
  { value: "purple", label: "Roxo" },
  { value: "pink", label: "Rosa" },
  { value: "red", label: "Vermelho" },
  { value: "orange", label: "Laranja" },
  { value: "yellow", label: "Amarelo" },
] as const;

export type Accent = (typeof ACCENTS)[number]["value"];

const KEY = "simtracehub.accent";

/** Paints the whole site. The browser remembers it, so the next page already opens in this colour. */
export function applyAccent(accent: Accent) {
  document.documentElement.dataset.accent = accent;
  try {
    localStorage.setItem(KEY, accent);
  } catch {
    // Storage blocked: the colour still comes with the account.
  }
}

/** Runs before the first paint, so the default colour does not flash. */
export const ACCENT_SCRIPT = `try{var a=localStorage.getItem("${KEY}");if(a)document.documentElement.dataset.accent=a}catch(e){}`;
