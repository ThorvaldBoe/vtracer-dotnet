const $ = (id) => document.getElementById(id);
const defaults = {
  clustering: 'ColorCluster', hierarchical: 'Stacked', mode: 'Spline', filterSpeckle: 4,
  colorPrecision: 6, layerDifference: 16, cornerThreshold: 60, lengthThreshold: 4,
  maxIterations: 10, spliceThreshold: 45, simplify: '', pathPrecision: '2', maxColors: '',
  optimize: '1', binaryThreshold: 128, binaryAdaptive: false, binaryAdaptiveWindow: 15,
  binaryAdaptiveT: 15, watershedDetail: 128, palette: '', traceSize: 'auto'
};
let selectedFile = null;
let selectedImageSize = null;
let currentSvg = null;
let sourceUrl = null;
let outputUrl = null;

async function setImage(file) {
  if (!file || !file.type.startsWith('image/')) return showError('Choose a supported image file.');
  if (sourceUrl) URL.revokeObjectURL(sourceUrl);
  selectedFile = file;
  selectedImageSize = null;
  sourceUrl = URL.createObjectURL(file);
  $('sourceImage').src = sourceUrl;
  $('sourceImage').hidden = false;
  $('sourceEmpty').hidden = true;
  $('imageMeta').textContent = file.name;
  $('convert').disabled = true;
  clearError();
  clearResult();
  try {
    const bitmap = await createImageBitmap(file);
    selectedImageSize = { width: bitmap.width, height: bitmap.height };
    bitmap.close();
    if (selectedImageSize.width * selectedImageSize.height > 16_000_000)
      throw new Error('This image is larger than the 16 megapixel limit.');
    $('imageMeta').textContent = `${file.name} · ${selectedImageSize.width} × ${selectedImageSize.height}`;
    $('convert').disabled = false;
    updateResolutionHint();
  } catch (error) {
    selectedImageSize = null;
    $('convert').disabled = true;
    showError(error.message || 'This image could not be decoded in the browser.');
  }
}

function traceDimensions(original) {
  const choice = $('traceSize').value;
  const longestSide = Math.max(original.width, original.height);
  let scale = 1;
  if (choice === 'auto') scale = Math.min(1, 224 / longestSide);
  else if (choice.endsWith('%')) scale = Number.parseFloat(choice) / 100;
  else if (choice !== 'original') scale = Math.min(1, Number(choice) / longestSide);
  return {
    width: Math.max(1, Math.round(original.width * scale)),
    height: Math.max(1, Math.round(original.height * scale))
  };
}

// A conservative fit to the measured Shoggoth trace. Actual runtime depends on image detail.
function estimateSeconds(longestSide) {
  if (longestSide <= 384) return 0.2 * (longestSide / 64) ** 3;
  return 28.7 * (longestSide / 384) ** 3.75;
}

function formatDuration(seconds) {
  if (seconds < 60) return `about ${Math.max(1, Math.round(seconds))} sec`;
  if (seconds < 3600) return `about ${Math.round(seconds / 60)} min`;
  return `about ${(seconds / 3600).toFixed(1)} hr`;
}

function updateResolutionHint() {
  if (!selectedImageSize) return;
  const trace = traceDimensions(selectedImageSize);
  const sourceEdge = Math.max(selectedImageSize.width, selectedImageSize.height);
  const traceEdge = Math.max(trace.width, trace.height);
  const estimate = formatDuration(estimateSeconds(traceEdge));
  const reduction = traceEdge < sourceEdge ? `Auto traces at ${trace.width} × ${trace.height} px; the SVG keeps the original ${selectedImageSize.width} × ${selectedImageSize.height} size.` : `Trace size: ${trace.width} × ${trace.height} px.`;
  $('resolutionHint').textContent = `${reduction} Estimated conversion: ${estimate}. Detailed artwork can take longer.`;
}

function clearResult() {
  currentSvg = null;
  if (outputUrl) URL.revokeObjectURL(outputUrl);
  outputUrl = null;
  $('resultImage').hidden = true;
  $('resultEmpty').hidden = false;
  $('resultMeta').textContent = 'Waiting for conversion';
  $('download').disabled = true;
  $('progressWrap').hidden = true;
  $('resultPanel').classList.remove('is-busy');
}

function clearError() { $('errorMessage').hidden = true; $('errorMessage').textContent = ''; }
function showError(message) { $('errorMessage').textContent = message; $('errorMessage').hidden = false; }

function optionsFromForm() {
  const number = (id) => Number($(id).value);
  const optionalNumber = (id) => $(id).value === '' ? null : Number($(id).value);
  return {
    clustering: $('clustering').value, hierarchical: $('hierarchical').value, mode: $('mode').value,
    filterSpeckle: number('filterSpeckle'), colorPrecision: number('colorPrecision'),
    layerDifference: number('layerDifference'), cornerThreshold: number('cornerThreshold'),
    lengthThreshold: number('lengthThreshold'), maxIterations: number('maxIterations'),
    spliceThreshold: number('spliceThreshold'), simplify: optionalNumber('simplify'),
    pathPrecision: $('pathPrecision').value === 'null' ? null : number('pathPrecision'),
    maxColors: optionalNumber('maxColors'), optimize: number('optimize'),
    binaryThreshold: number('binaryThreshold'), binaryAdaptive: $('binaryAdaptive').checked,
    binaryAdaptiveWindow: number('binaryAdaptiveWindow'), binaryAdaptiveT: number('binaryAdaptiveT'),
    watershedDetail: number('watershedDetail'),
    palette: $('palette').value.split(',').map(x => x.trim()).filter(Boolean)
  };
}

function renderProgress(status, tracker) {
  const elapsed = tracker.workStartedAt == null ? 0 : performance.now() - tracker.workStartedAt;
  const estimatedPercent = tracker.workStartedAt == null ? 0 : Math.min(94, Math.floor(elapsed / tracker.estimateMs * 85));
  const percent = Math.max(status.percent, estimatedPercent);
  $('progressWrap').hidden = false;
  $('resultPanel').classList.add('is-busy');
  $('progressLabel').textContent = status.status === 'queued' ? 'Waiting for the current conversion' : status.phase;
  $('progressPercent').textContent = `${percent}%`;
  $('progressBar').style.width = `${percent}%`;
  $('progressHint').textContent = elapsed > tracker.estimateMs
    ? 'Taking longer than the estimate; detailed image regions can take much longer to merge.'
    : `Estimated ${formatDuration(tracker.estimateMs / 1000)}. Estimate is based on one benchmark image.`;
}

async function pollProgress(requestId, tracker) {
  while (!tracker.stopped) {
    try {
      const response = await fetch(`/api/trace/${requestId}/progress`, { cache: 'no-store' });
      if (response.ok) {
        const status = await response.json();
        if (status.status === 'running' && tracker.workStartedAt == null) tracker.workStartedAt = performance.now();
        renderProgress(status, tracker);
      }
    } catch { /* The trace request owns error reporting. */ }
    await new Promise(resolve => setTimeout(resolve, 700));
  }
}

async function convert() {
  if (!selectedFile || !selectedImageSize) return;
  clearError();
  const button = $('convert');
  button.disabled = true;
  button.textContent = 'Preparing image…';
  $('resultMeta').textContent = 'Converting…';
  $('progressWrap').hidden = false;
  $('resultPanel').classList.add('is-busy');
  $('progressLabel').textContent = 'Preparing image';
  $('progressPercent').textContent = '0%';
  $('progressBar').style.width = '0%';

  const file = selectedFile;
  const original = selectedImageSize;
  const requestId = crypto.randomUUID();
  const trace = traceDimensions(original);
  const estimateMs = estimateSeconds(Math.max(trace.width, trace.height)) * 1000;
  const tracker = { stopped: false, workStartedAt: null, estimateMs: Math.max(estimateMs, 200) };
  const pollTask = pollProgress(requestId, tracker);
  try {
    const bitmap = await createImageBitmap(file);
    const canvas = document.createElement('canvas');
    canvas.width = trace.width; canvas.height = trace.height;
    const context = canvas.getContext('2d', { willReadFrequently: true });
    context.drawImage(bitmap, 0, 0, trace.width, trace.height);
    bitmap.close();
    const rgba = context.getImageData(0, 0, trace.width, trace.height).data;
    const form = new FormData();
    form.append('width', String(trace.width)); form.append('height', String(trace.height));
    form.append('originalWidth', String(original.width)); form.append('originalHeight', String(original.height));
    form.append('requestId', requestId);
    form.append('options', JSON.stringify(optionsFromForm()));
    form.append('rgba', new Blob([rgba], { type: 'application/octet-stream' }), 'pixels.rgba');
    button.textContent = 'Tracing paths…';
    const response = await fetch('/api/trace', { method: 'POST', body: form });
    const data = await response.json();
    if (!response.ok) throw new Error(data.error || 'The conversion could not be completed.');
    currentSvg = data.svg;
    outputUrl = URL.createObjectURL(new Blob([currentSvg], { type: 'image/svg+xml' }));
    $('resultImage').src = outputUrl;
    $('resultImage').hidden = false;
    $('resultEmpty').hidden = true;
    $('resultPanel').classList.remove('is-busy');
    $('progressLabel').textContent = 'Conversion complete';
    $('progressPercent').textContent = '100%';
    $('progressBar').style.width = '100%';
    $('progressHint').textContent = `Traced at ${data.width} × ${data.height}; SVG retains ${data.originalWidth} × ${data.originalHeight}.`;
    $('resultMeta').textContent = `${data.originalWidth} × ${data.originalHeight} · ${(new Blob([currentSvg]).size / 1024).toFixed(1)} KB`;
    $('download').disabled = false;
  } catch (error) {
    $('resultMeta').textContent = 'Conversion failed';
    showError(error.message || 'The image could not be converted.');
  } finally {
    tracker.stopped = true;
    await pollTask;
    button.disabled = !selectedFile || !selectedImageSize;
    button.innerHTML = 'Convert to SVG <span>↗</span>';
  }
}

$('fileInput').addEventListener('change', (event) => setImage(event.target.files[0]));
$('loadSample').addEventListener('click', async () => {
  const button = $('loadSample');
  button.disabled = true;
  try {
    const response = await fetch('/samples/shapes.png');
    if (!response.ok) throw new Error('The sample image could not be loaded.');
    const blob = await response.blob();
    const selection = new DataTransfer();
    selection.items.add(new File([blob], 'shapes.png', { type: 'image/png' }));
    $('fileInput').files = selection.files;
    $('fileInput').dispatchEvent(new Event('change', { bubbles: true }));
  } catch (error) {
    showError(error.message || 'The sample image could not be loaded.');
  } finally {
    button.disabled = false;
  }
});
$('convert').addEventListener('click', convert);
$('traceSize').addEventListener('change', updateResolutionHint);
$('filterSpeckle').addEventListener('input', (event) => $('speckleOut').textContent = `${event.target.value} px`);
$('download').addEventListener('click', () => {
  if (!currentSvg) return;
  const anchor = document.createElement('a');
  anchor.href = outputUrl; anchor.download = `${selectedFile.name.replace(/\.[^.]+$/, '') || 'trace'}.svg`;
  anchor.click();
});
$('reset').addEventListener('click', () => {
  for (const [id, value] of Object.entries(defaults)) $(id).type === 'checkbox' ? $(id).checked = value : $(id).value = value;
  $('filterSpeckle').dispatchEvent(new Event('input'));
  updateResolutionHint();
  clearError();
});
const dropzone = $('dropzone');
for (const eventName of ['dragenter', 'dragover']) dropzone.addEventListener(eventName, (event) => { event.preventDefault(); dropzone.classList.add('dragover'); });
for (const eventName of ['dragleave', 'drop']) dropzone.addEventListener(eventName, (event) => { event.preventDefault(); dropzone.classList.remove('dragover'); });
dropzone.addEventListener('drop', (event) => setImage(event.dataTransfer.files[0]));
$('filterSpeckle').dispatchEvent(new Event('input'));
