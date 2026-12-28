"""主菜单的房间底噪：很轻的通风声加一点电流声，首尾相接。自己合成，不用任何素材。"""
import wave
from pathlib import Path
import numpy as np
RATE, SEC = 11025, 11
n = RATE * SEC; rng = np.random.default_rng(7); f = np.fft.rfftfreq(n, 1 / RATE); x = np.arange(n) / RATE
shape = 1 / (1 + (f / 140) ** 2) * (f > 28) + 0.02 * np.exp(-((f - 900) / 500) ** 2)
air = np.fft.irfft(shape * np.exp(2j * np.pi * rng.random(len(f))), n); air /= np.abs(air).max()
k = lambda hz: round(hz * SEC) / SEC   # 凑成整数个周期，接头处听不出来
y = air * (0.85 + 0.15 * np.sin(2 * np.pi * k(0.18) * x)) + 0.05 * np.sin(2 * np.pi * k(100) * x) + 0.02 * np.sin(2 * np.pi * k(200) * x)
y = y / np.abs(y).max() * 0.5
with wave.open(str(Path(__file__).parent / "room.wav"), "wb") as w: w.setnchannels(1); w.setsampwidth(2); w.setframerate(RATE); w.writeframes((y * 32767).astype("<i2").tobytes())
