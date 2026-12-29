"use client";

import { useEffect, useRef, type RefObject } from "react";

const modalStack: RefObject<HTMLElement | null>[] = [];

/**
 * Acessibilidade mínima de modal: Esc fecha, foco inicial dentro do
 * diálogo, Tab preso no diálogo e foco devolvido a quem abriu.
 * Retorna a ref para o contêiner do diálogo.
 */
export function useModalA11y<T extends HTMLElement>(
  active: boolean,
  onClose: () => void,
) {
  const ref = useRef<T | null>(null);
  const onCloseRef = useRef(onClose);
  useEffect(() => {
    onCloseRef.current = onClose;
  }, [onClose]);

  useEffect(() => {
    if (!active) return;
    // Pilha de modais: só o do topo responde ao Esc/Tab (confirmar
    // exclusão não fecha o detalhe atrás) e o fundo não rola.
    modalStack.push(ref);
    const previousOverflow = document.body.style.overflow;
    document.body.style.overflow = "hidden";
    const previouslyFocused = document.activeElement as HTMLElement | null;
    const node = ref.current;
    const focusables = () =>
      node
        ? Array.from(
            node.querySelectorAll<HTMLElement>(
              'a[href], button:not([disabled]), input:not([disabled]), select:not([disabled]), textarea:not([disabled]), [tabindex]:not([tabindex="-1"])',
            ),
          ).filter((el) => el.offsetParent !== null || el === document.activeElement)
        : [];

    const first = focusables()[0];
    (first ?? node)?.focus?.();

    function onKeyDown(e: KeyboardEvent) {
      if (modalStack[modalStack.length - 1] !== ref) return;
      if (e.key === "Escape") {
        e.preventDefault();
        onCloseRef.current();
        return;
      }
      if (e.key !== "Tab" || !node) return;
      const items = focusables();
      if (items.length === 0) return;
      const firstEl = items[0];
      const lastEl = items[items.length - 1];
      if (e.shiftKey && document.activeElement === firstEl) {
        e.preventDefault();
        lastEl.focus();
      } else if (!e.shiftKey && document.activeElement === lastEl) {
        e.preventDefault();
        firstEl.focus();
      }
    }

    document.addEventListener("keydown", onKeyDown, true);
    return () => {
      document.removeEventListener("keydown", onKeyDown, true);
      const idx = modalStack.indexOf(ref);
      if (idx >= 0) modalStack.splice(idx, 1);
      if (modalStack.length === 0) document.body.style.overflow = previousOverflow;
      previouslyFocused?.focus?.();
    };
  }, [active]);

  return ref;
}
