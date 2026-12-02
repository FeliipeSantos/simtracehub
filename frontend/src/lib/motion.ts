/** "smooth" unless the system asks for reduced motion, for scrollIntoView and scrollTo. */
export function scrollMotion(): ScrollBehavior {
  return typeof window !== "undefined" && window.matchMedia("(prefers-reduced-motion: reduce)").matches ? "auto" : "smooth";
}
