import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { useOrgId } from '../assets/assets';
import type { Position } from './position';

type CreationProof = components['schemas']['CreationProof'];

interface Given { type: string | null; declared: readonly string[]; position: Position | null }
const nothingFor = (type: string | null): Given => ({ type, declared: [], position: null });

/**
 * What new work of a type asks for, and what the person has given for it. Null stands for the type that requests get.
 * An empty type asks for nothing, because none is chosen yet. With another type the answers start again.
 */
export function useCreationConditions(type: string | null) {
  const orgId = useOrgId();
  const { data, error } = useQuery({
    queryKey: ['orgs', orgId, 'field-rules', 'creation', type],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/field-rules/creation', {
      params: { path: { orgId }, query: type === null ? {} : { workTypeId: type } }, signal,
    })),
    enabled: type !== '',
  });
  const [kept, setKept] = useState(() => nothingFor(type));
  const given = kept.type === type ? kept : nothingFor(type);
  const proof: CreationProof | null = given.declared.length > 0 || given.position
    ? { declared: [...given.declared], position: given.position }
    : null;
  return {
    conditions: data ?? [],
    error,
    given,
    declare: (id: string, isDeclared: boolean) => setKept({
      ...given, declared: isDeclared ? [...given.declared, id] : given.declared.filter((one) => one !== id),
    }),
    place: (position: Position) => setKept({ ...given, position }),
    /** The part of the new work that carries the proof. Without one it is left out. */
    body: proof ? { proof } : {},
  };
}

export type Creation = ReturnType<typeof useCreationConditions>;
