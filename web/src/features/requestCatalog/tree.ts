interface Node { id: string; parentId: string | null; position?: number; name: string }
export interface Placed<T> { category: T; path: string[] }

/** The categories in the order of the tree, each one with the names above it. A parent that nobody can see counts as none. */
export function inTreeOrder<T extends Node>(categories: readonly T[]): Placed<T>[] {
  const known = new Set(categories.map(({ id }) => id));
  const walk = (parentId: string | null, path: string[]): Placed<T>[] => categories
    .filter((one) => (one.parentId !== null && known.has(one.parentId) ? one.parentId : null) === parentId)
    .sort((a, b) => (a.position ?? 0) - (b.position ?? 0) || a.name.localeCompare(b.name))
    .flatMap((category) => [{ category, path }, ...walk(category.id, [...path, category.name])]);
  return walk(null, []);
}

/** The category itself and everything below it. */
export function withBelow(categories: readonly Pick<Node, 'id' | 'parentId'>[], id: string): Set<string> {
  const found = new Set([id]);
  let size = 0;
  while (size !== found.size) {
    size = found.size;
    categories.filter(({ parentId }) => parentId !== null && found.has(parentId)).forEach((one) => found.add(one.id));
  }

  return found;
}
