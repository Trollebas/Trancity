# Trancity

Доработка (патч) игры **Trancity** — 3D-симулятора городского электротранспорта (трамваи, троллейбусы, автобусы) с редактором карт.

This repository contains the source of the Trancity patch (based on the work of Sergei "rew" Permyakov) and its rendering/engine library **DotR**.

## Структура репозитория

| Директория / файл | Описание |
|---|---|
| `Trancity.sln` | Решение Visual Studio, объединяющее оба проекта |
| `Trancity/` | Основная игра и редактор карт (WinExe, .NET Framework 2.0, Windows Forms) |
| `DotR/` | Библиотека движка: рендеринг, GUI, математика, звук, ввод, работа с миром |
| `Trancity/README.md` | История версий патча (0.5 → 0.6.x) и авторы оригинальной доработки |

### Компоненты

- **Trancity** — исполняемая игра/редактор (`net20`, WinForms, x86/x64). Использует SlimDX (DirectX 9) для рендеринга.
- **DotR** — библиотека классов (.NET Framework 2.0) со слоем абстракции рендеринга:
  - `Renderer/` — реализации устройств рендеринга: Direct3D 9 (`DX9RenderDevice`) и OpenGL (`OGLRenderDevice`);
  - `Controls/`, `GUI/` — компоненты отрисовки (RenderForm, RenderPanel) и GUI;
  - `Math/`, `World/` — математика и камера;
  - `Sound/`, `Input/` — звук и ввод.

## История версий (кратко)

- **до 0.5** — только трамваи, одна карта, без редактора;
- **0.5** — редактор карт, троллейбусы и автобусы;
- **0.6** — объекты на картах;
- **0.6.2.6** — добавление моделей трамваев;
- **0.6.2.9** — рельсы и контактная сеть разделены;
- **0.6.3** — скайбокс, кастомные модели сплайнов (дороги и рельсы).
- **0.6.4** — поддержка отмены изменений в редакторе, изменение освещения дорог и новый звуковой двжиок.
- **0.6.5** — локальная сеть, колесо мыши в редакторе, исправление давних ошибок и стабильная работа игры.

Полное описание истории и авторов см. в [`Trancity/README.md`](Trancity/README.md).

## Требования

- Windows;
- .NET Framework 2.0 (или совместимый);
- DirectX 9 (SlimDX SDK January 2012) — требуется для сборки проекта Trancity;
- Visual Studio (или MSBuild) для сборки решения.

## Сборка

```bat
msbuild Trancity.sln /p:Configuration=Release /p:Platform=x86
```

или откройте `Trancity.sln` в Visual Studio и соберите конфигурацию `Release|x86` / `Release|x64`.

> **Примечание:** проект Trancity ссылается на SlimDX по абсолютному пути
> (`C:\Program Files (x86)\SlimDX SDK (January 2012)\Bin\net20\...`). При необходимости
> скорректируйте `HintPath` в `Trancity/Trancity.csproj` под вашу установку SlimDX.

Конфигурации сборки: `Debug`, `Release`; платформы: `x86`, `x64`, а также `GLx86`, `GLx64` (варианты с OpenGL-рендерером).

## Авторы

Оригинальная доработка Trancity:

- Саша Сластенин
- Андрей "vb2005" Николин
- Сергей "rew" Пермяков
- hikayamasan353 aka RACE

Продолжение (Trancity 0.6.5.1): (c) Trollebas
## Лицензия

MIT License — см. файл [`Trancity/LICENSE`](Trancity/LICENSE). Copyright (c) 2026.
