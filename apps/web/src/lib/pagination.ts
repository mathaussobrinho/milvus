/**
 * Paginação do backend (fase1-2): sem page/pageSize a API devolve a lista
 * pura; com page e/ou pageSize devolve { items, page, pageSize, total }.
 * Este helper aceita os dois formatos.
 */
export type Paged<T> = {
  items: T[];
  page: number;
  pageSize: number;
  total: number;
};

export function unwrapPaged<T>(data: unknown): Paged<T> {
  if (Array.isArray(data)) {
    return { items: data as T[], page: 1, pageSize: data.length, total: data.length };
  }
  if (data && typeof data === "object") {
    const d = data as Partial<Paged<T>>;
    const items = Array.isArray(d.items) ? d.items : [];
    return {
      items,
      page: typeof d.page === "number" ? d.page : 1,
      pageSize: typeof d.pageSize === "number" ? d.pageSize : items.length,
      total: typeof d.total === "number" ? d.total : items.length,
    };
  }
  return { items: [], page: 1, pageSize: 0, total: 0 };
}

export function unwrapItems<T>(data: unknown): T[] {
  return unwrapPaged<T>(data).items;
}
