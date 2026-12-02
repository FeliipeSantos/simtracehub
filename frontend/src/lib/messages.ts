// The API returns English messages (stable for clients and logs). The web app shows them in Portuguese.
const EXACT: Record<string, string> = {
  "Invalid e-mail address.": "E-mail inválido.",
  "Invalid e-mail or password.": "E-mail ou senha inválidos.",
  "An account with this e-mail already exists.": "Já existe uma conta com este e-mail.",
  "Password must have at least 10 characters.": "A senha deve ter pelo menos 10 caracteres.",
  "Password must have at most 128 characters.": "A senha deve ter no máximo 128 caracteres.",
  "Password must contain letters and numbers.": "A senha deve conter letras e números.",
  "Current password is incorrect.": "A senha atual está incorreta.",
  "Display name must have between 2 and 60 characters.": "O nome deve ter entre 2 e 60 caracteres.",
  "Device name must have between 1 and 80 characters.": "O nome deve ter entre 1 e 80 caracteres.",
  "Units must be 'metric' or 'imperial'.": "Unidade inválida.",
  "Unknown accent color.": "Cor inválida.",
  "Country must be a two-letter ISO code.": "País inválido.",
  "Invalid time zone.": "Fuso horário inválido.",
  "Select between 2 and 4 laps.": "Selecione de 2 a 4 voltas.",
  "One or more validation errors occurred.": "Verifique os campos destacados.",
  "Authentication failed.": "Sua sessão expirou. Entre novamente.",
};

const PATTERNS: [RegExp, (m: RegExpMatchArray) => string][] = [
  [/^Your plan allows (\d+) active devices\./, (m) => `Seu plano permite ${m[1]} dispositivos ativos. Revogue um antes de adicionar outro.`],
  [/^(.+) was not found\.$/, () => "Registro não encontrado."],
];

export function translate(message: string | undefined): string | undefined {
  if (!message) return message;
  if (EXACT[message]) return EXACT[message];
  for (const [re, fn] of PATTERNS) {
    const m = message.match(re);
    if (m) return fn(m);
  }
  return message;
}
