-- SimDash: publica el estado del coche propio para simdash.exe (dashboard en el móvil).
--
-- La memoria compartida clásica de AC (acpmf_*) no tiene luces, intermitentes ni limpias; CSP sí.
-- Esta app solo LEE `ac.getCar(0)` y copia unos pocos valores a una memoria compartida con el
-- prefijo `AcTools.CSP.Limited.`, que CSP permite a cualquier script. No toca controles, física
-- ni nada del juego.
--
-- La disposición debe coincidir con `CspCarState` en src/SimDash/Telemetry/AcStructs.cs.

local LAYOUT = [[
  int version;
  int counter;
  int flags;
  int wiperMode;
  int wiperModes;
  int tcMode;
  int tcModes;
  int absMode;
  int absModes;
  float rpmLimiter;
  int gearCount;
  float speedLimiter;
]]

local VERSION = 1

-- Bits de `flags` (igual que CspFlags en C#).
local FLAGS = {
  { 'headlightsActive', 1 },
  { 'highBeams', 2 },
  { 'turningLeftLights', 4 },
  { 'turningRightLights', 8 },
  { 'hazardLights', 16 },
  { 'turningLightsActivePhase', 32 },
  { 'hornActive', 64 },
  { 'tractionControlInAction', 128 },
  { 'absInAction', 256 },
  { 'manualPitsSpeedLimiterEnabled', 512 },
  { 'isEngineLimiterOn', 1024 },
  { 'hasTurningLights', 2048 },
  { 'hasLowBeams', 4096 },
  { 'extraA', 8192 },
  { 'extraB', 16384 },
  { 'isInPitlane', 32768 },
}

local NUMBERS = {
  { 'wiperSelectedMode', 'wiperMode' },
  { 'wiperModes', 'wiperModes' },
  { 'tractionControlMode', 'tcMode' },
  { 'tractionControlModes', 'tcModes' },
  { 'absMode', 'absMode' },
  { 'absModes', 'absModes' },
  { 'rpmLimiter', 'rpmLimiter' },
  { 'gearCount', 'gearCount' },
  { 'speedLimiter', 'speedLimiter' },
}

local mmf = nil
local mmfError = nil
local counter = 0
local lastFlags = 0
local available = {}

local function has(car, key)
  local ok, value = pcall(function() return car[key] end)
  return ok and value ~= nil
end

local function open()
  local ok, result = pcall(ac.writeMemoryMappedFile, 'AcTools.CSP.Limited.SimDash.v1', LAYOUT)
  if ok then
    mmf = result
    mmf.version = VERSION
  else
    mmfError = tostring(result)
  end
end

open()

-- Distintas versiones de CSP tienen distintos campos: se comprueba una vez cuáles existen, en cuanto hay coche
-- (si al cargar la app aún no lo había, antes se quedaba sin campos para siempre y sin testigos).
local checked = false
local function checkFields(car)
  for _, f in ipairs(FLAGS) do available[f[1]] = has(car, f[1]) end
  for _, n in ipairs(NUMBERS) do available[n[1]] = has(car, n[1]) end
  checked = true
end

function script.update(dt)
  if not mmf then return end
  local car = ac.getCar(0)
  if not car then return end
  if not checked then checkFields(car) end

  local flags = 0
  for _, f in ipairs(FLAGS) do
    if available[f[1]] and car[f[1]] then flags = flags + f[2] end
  end
  for _, n in ipairs(NUMBERS) do
    if available[n[1]] then mmf[n[2]] = tonumber(car[n[1]]) or 0 end
  end

  counter = (counter + 1) % 2000000000
  lastFlags = flags
  mmf.flags = flags
  mmf.counter = counter
end

local function line(label, on)
  ui.text(label)
  ui.sameLine(150)
  if on then ui.textColored('SÍ', rgbm(0.3, 1, 0.5, 1)) else ui.textColored('no', rgbm(1, 1, 1, 0.4)) end
end

function script.windowMain(dt)
  if not mmf then
    ui.textColored('No se pudo abrir la memoria compartida:', rgbm(1, 0.4, 0.3, 1))
    ui.textWrapped(mmfError or '?')
    return
  end
  ui.text('Enviando a simdash (' .. counter .. ')')
  ui.separator()
  line('Luces', bit.band(lastFlags, 1) ~= 0)
  line('Largas', bit.band(lastFlags, 2) ~= 0)
  line('Intermitente izq.', bit.band(lastFlags, 4) ~= 0)
  line('Intermitente der.', bit.band(lastFlags, 8) ~= 0)
  line('Warning', bit.band(lastFlags, 16) ~= 0)
  line('Limitador boxes', bit.band(lastFlags, 512) ~= 0)
  ui.text('Limpias: ' .. tostring(mmf.wiperMode) .. ' / ' .. tostring(mmf.wiperModes))
end
