// Golden fixture (specs/127 T078): the starter Gain.
export default device({
  kind: "audio",
  name: "Gain",
  params: {
    gain: db(0, -24, 24).describe("Output level"),
  },
  process(l, r) {
    const g = dbToGain(smooth(gain));
    return [l * g, r * g];
  },
});
