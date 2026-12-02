"use client";

import { useEffect, useRef, type RefObject } from "react";

const FOCUSABLE = 'a[href], button:not([disabled]), input:not([disabled]), select:not([disabled]), textarea:not([disabled]), [tabindex]:not([tabindex="-1"])';

/**
 * Keyboard behaviour of a modal dialog: focus moves into it when it opens, Tab stays inside, Escape closes it and focus
 * goes back to what had it before.
 */
export function useDialog(ref: RefObject<HTMLElement | null>, onClose: () => void, canClose = true) {
  const close = useRef(onClose);
  const allowed = useRef(canClose);
  useEffect(() => {
    close.current = onClose;
    allowed.current = canClose;
  });

  useEffect(() => {
    const before = document.activeElement as HTMLElement | null;
    const box = ref.current;
    const items = () => (box ? [...box.querySelectorAll<HTMLElement>(FOCUSABLE)] : []);
    (box?.querySelector<HTMLElement>("[data-autofocus]") ?? items()[0] ?? box)?.focus();

    const onKey = (e: KeyboardEvent) => {
      if (e.key === "Escape" && allowed.current) {
        e.preventDefault();
        close.current();
      } else if (e.key === "Tab" && box) {
        const list = items();
        if (list.length === 0) return e.preventDefault();
        const first = list[0];
        const last = list[list.length - 1];
        if (e.shiftKey && (document.activeElement === first || !box.contains(document.activeElement))) {
          e.preventDefault();
          last.focus();
        } else if (!e.shiftKey && (document.activeElement === last || !box.contains(document.activeElement))) {
          e.preventDefault();
          first.focus();
        }
      }
    };
    document.addEventListener("keydown", onKey);
    return () => {
      document.removeEventListener("keydown", onKey);
      // The opener may be gone (a menu item); then the caller puts focus back itself.
      if (before?.isConnected) before.focus();
    };
  }, [ref]);
}
