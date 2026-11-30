/**
 * Whether the site offers sign-up (REGISTRATION_ENABLED, read at run time). The API enforces it with the same variable.
 * Anything other than "true" hides it.
 */
export function registrationEnabled(): boolean {
  return (process.env.REGISTRATION_ENABLED || "true").trim().toLowerCase() === "true";
}
