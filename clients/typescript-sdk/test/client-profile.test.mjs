import assert from 'node:assert/strict';
import { test } from 'node:test';
import { createClientProfile } from '../dist/client-profile.js';

test('profile separates authority, public client and stable subject', () => {
  const settings = {
    authority: 'https://api.example.test',
    clientId: 'managed-web',
    redirectUri: 'https://web.example.test/callback',
    scopes: ['warehouse.read', 'offline_access'],
  };
  const profile = createClientProfile(settings);
  const partition = profile.sessionPartition('20');
  assert.notEqual(partition, profile.sessionPartition('21'));
  assert.notEqual(partition, createClientProfile({ ...settings, clientId: 'other' }).sessionPartition('20'));
  assert.notEqual(partition, createClientProfile({ ...settings, authority: 'https://other.example.test' }).sessionPartition('20'));
  assert.throws(() => createClientProfile({ ...settings, redirectUri: 'http://web.example.test/callback' }));
  assert.throws(() => createClientProfile({ ...settings, scopes: ['warehouse.read offline_access'] }));
});
