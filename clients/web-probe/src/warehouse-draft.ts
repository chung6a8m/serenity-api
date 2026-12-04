import type { WarehouseRow, WarehouseUpdateInput } from '../../typescript-sdk/src/generated.js';

export type WarehouseRecord = WarehouseRow & { WarehouseId: string };

export interface WarehouseFields {
  code: string;
  name: string;
  note: string;
  clearNote: boolean;
  active: boolean;
  writeNote?: boolean;
}

export interface WarehouseDraft {
  original?: WarehouseRecord;
  fields: WarehouseFields;
  needsReview: boolean;
}

export interface WarehouseContinuation {
  subject: string;
  draft: WarehouseDraft;
}

export function restoreWarehouseDraft(subject: string, continuation?: WarehouseContinuation) {
  return continuation?.subject === subject ? continuation.draft : undefined;
}

export function warehouseUpdate(original: WarehouseRecord, fields: WarehouseFields): WarehouseUpdateInput | undefined {
  const entity: WarehouseUpdateInput['Entity'] = {};
  const code = fields.code.trim();
  const name = fields.name.trim();
  if (code !== original.Code) entity.Code = code;
  if (name !== original.Name) entity.Name = name;
  if (fields.active !== original.IsActive) entity.IsActive = fields.active;
  const originalNote = original.Note ?? null;
  const note = fields.clearNote ? null : fields.note;
  if (note !== originalNote && (fields.clearNote || fields.writeNote || note !== (originalNote ?? ''))) {
    entity.Note = note;
  }
  if (Object.keys(entity).length === 0) return undefined;
  return { EntityId: original.WarehouseId, Version: original.Version, Entity: entity };
}
