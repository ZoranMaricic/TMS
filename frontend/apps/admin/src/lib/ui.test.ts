import { tenantKeyProblem } from '@tms/api-client';
import { describe, expect, it } from 'vitest';
import { generatePassword, keyFromName, passwordStrength } from './ui';

describe('admin helpers', () => {
  it('suggests a key from the company name', () => {
    expect(keyFromName('Petrović Trans d.o.o.')).toBe('petrovic-trans');
    expect(keyFromName('Đurić & Sinovi DOO')).toBe('djuric-sinovi');
    expect(keyFromName('Rila Logistics EOOD')).toBe('rila-logistics');
    expect(keyFromName('  ')).toBe('');
    expect(keyFromName('a'.repeat(40)).length).toBe(30);
  });

  it('checks the key like the server', () => {
    expect(tenantKeyProblem('')).toBe('tenant_key_required');
    expect(tenantKeyProblem('a')).toBe('invalid_tenant_key');
    expect(tenantKeyProblem('9abc')).toBeNull();
    expect(tenantKeyProblem('ab--')).toBe('invalid_tenant_key');
    expect(tenantKeyProblem('abc-')).toBe('invalid_tenant_key');
    expect(tenantKeyProblem('Abc')).toBe('invalid_tenant_key');
    expect(tenantKeyProblem('a'.repeat(31))).toBe('invalid_tenant_key');
    expect(tenantKeyProblem('admin')).toBe('tenant_key_reserved');
    expect(tenantKeyProblem('petrovic-driver')).toBe('tenant_key_reserved');
    expect(tenantKeyProblem('petrovic', ['petrovic'])).toBe('tenant_exists');
    expect(tenantKeyProblem('petrovic-2')).toBeNull();
  });

  it('rates passwords and generates strong ones', () => {
    expect(passwordStrength('')).toBe('empty');
    expect(passwordStrength('abcdefghij')).toBe('weak');
    expect(passwordStrength('abcdefgh12')).toBe('fair');
    expect(passwordStrength('Abcdefgh-12345')).toBe('strong');
    const p = generatePassword();
    expect(p).toHaveLength(18);
    expect(passwordStrength(p)).not.toBe('weak');
    expect(p).not.toMatch(/[0O1lI]/);
    expect(generatePassword()).not.toBe(p);
  });
});
