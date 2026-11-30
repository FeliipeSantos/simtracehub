/** Address of the source code of this deployment (SOURCE_CODE_URL). Only https addresses are offered. */
export function sourceCodeUrl(): string | null {
  const value = (process.env.SOURCE_CODE_URL ?? "").trim();
  try {
    return new URL(value).protocol === "https:" ? value : null;
  } catch {
    return null;
  }
}
