// Golden fixture (specs/127 T078): soft clipping with a helper and a ternary.
function shape(x, k) {
  return tanh(x * k) / k;
}

export default device({
  kind: "audio",
  name: "Soft drive",
  params: {
    amount: db(12, 0, 36),
    hard: toggle(false),
  },
  process(l, r) {
    const k = dbToGain(smooth(amount));
    const y = hard ? clamp(l * k, -1, 1) / k : shape(l, k);
    return [y, shape(r, k)];
  },
});
