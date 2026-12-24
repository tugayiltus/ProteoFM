export type SecondFactor = 'code' | 'recoveryCode';

/** The two values as the server wants them: what is not used is null. */
export const secondFactorOf = (values: Record<SecondFactor, string>) => ({
  code: values.code.trim() || null,
  recoveryCode: values.recoveryCode.trim() || null,
});
