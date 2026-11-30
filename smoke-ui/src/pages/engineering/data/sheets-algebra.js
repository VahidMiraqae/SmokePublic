// Cheat-sheet rows for linear algebra and statistics. Each row is [quantity, formula, note].

export const SHEET_ADDITIONS = [
  {
    id: 'algebra',
    title: 'Linear algebra and statistics',
    rows: [
      ['Linear system', 'A x = b,  x = A⁻¹ b', 'Gaussian elimination with partial pivoting'],
      ['Residual', 'r = A x − b', 'Check: max |r| should be near zero'],
      ['Symmetric eigenproblem', 'A v = λ v,  λ real, eigenvectors orthogonal', 'Jacobi rotations'],
      ['Fourier coefficients (half-period L)', 'a0 = (1/2L) ∫f;  a_n = (1/L) ∫f cos(nπx/L);  b_n = (1/L) ∫f sin(nπx/L)', 'Integrals over [−L, L]'],
      ['Fourier partial sum', 'S_N(x) = a0 + Σ (a_n cos(nπx/L) + b_n sin(nπx/L))', 'Sum over n = 1 to N'],
      ['Least-squares line', 'y = a + b x,  b = (n Σxy − Σx Σy) / (n Σx² − (Σx)²),  a = (Σy − b Σx) / n', ''],
      ['Coefficient of determination', 'R² = 1 − SS_res / SS_tot', '1 is a perfect fit'],
      ['Normal distribution', 'z = (x − μ) / σ,  P(a < X < b) = Φ(zb) − Φ(za)', 'Φ is the standard normal cdf'],
      ['Weibull reliability', 'R(t) = exp[−(t/η)^β],  F(t) = 1 − R(t)', 'β shape, η scale'],
      ['Weibull pdf', 'f(t) = (β/η) (t/η)^(β−1) exp[−(t/η)^β]', ''],
      ['Weibull mean life', 'MTTF = η Γ(1 + 1/β)', ''],
      ['Weibull time at reliability R', 't = η (−ln R)^(1/β)', ''],
    ],
  },
]
