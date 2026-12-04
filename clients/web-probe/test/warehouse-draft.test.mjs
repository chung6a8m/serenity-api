import assert from 'node:assert/strict';
import { test } from 'node:test';
import { restoreWarehouseDraft, warehouseUpdate } from '../dist/web-probe/src/warehouse-draft.js';

const original = {
  WarehouseId: '00000000-0000-4000-8000-000000000001',
  Version: '00000000-0000-4000-8000-000000000002',
  Code: 'W01', Name: 'Warehouse', Note: 'Existing note', IsActive: true,
};
const fields = { code: 'W01', name: 'Warehouse', note: 'Existing note', clearNote: false, active: true };

test('update keeps unchanged fields absent and carries the original version', () => {
  assert.deepEqual(warehouseUpdate(original, { ...fields, name: 'Updated', active: false }), {
    EntityId: '00000000-0000-4000-8000-000000000001',
    Version: '00000000-0000-4000-8000-000000000002',
    Entity: { Name: 'Updated', IsActive: false },
  });
  assert.equal(warehouseUpdate(original, fields), undefined);
});

test('update distinguishes a blank note from an explicitly cleared note', () => {
  assert.deepEqual(warehouseUpdate(original, { ...fields, note: '' }).Entity, { Note: '' });
  assert.deepEqual(warehouseUpdate(original, { ...fields, clearNote: true }).Entity, { Note: null });
  assert.equal(warehouseUpdate({ ...original, Note: undefined }, { ...fields, note: '' }), undefined);
});

test('a reauthentication draft is available only for its original subject', () => {
  const draft = { original, fields: { ...fields, name: 'Unsaved name' }, needsReview: false };
  assert.equal(restoreWarehouseDraft('42', { subject: '42', draft }), draft);
  assert.equal(restoreWarehouseDraft('43', { subject: '42', draft }), undefined);
});
