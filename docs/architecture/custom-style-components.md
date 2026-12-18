# 自定义启动画面：组件与特性架构及迁移方案

> 状态：Phase 0 / 1 / 2 已在 `feature/custom-style-components` 分支落地；Phase 3 / 4 待后续  
> 参考项目：[OhMyLockScreen](https://github.com/HelloWRC/OhMyLockScreen)  
> 目标读者：维护 PortedSplashScreen 自定义样式设计器与渲染器的人

## 0. 当前落地进度

已完成：

- 新增 `ElementFeature`、`CustomSplashFeatureKinds`。
- 新增组件注册表 `CustomSplashComponentRegistry`，新增元素、显示名与组件私有属性都从描述符生成。
- 新增特性注册表 `CustomSplashFeatureRegistry`，统一圆角、描边、阴影、蒙版、透明度、旋转的读取。
- 新增 `CustomSplashStyleMigration`，v1 样式自动派生特性，v2 同时保留扁平字段。
- 样式版本升至 2，读写兼容 v1；未知特性字段保留。
- 渲染器增加特性管线：圆角裁剪、描边、阴影、蒙版、透明度、旋转可应用到所有组件。
- 蒙版已支持作为通用特性：线性/径向渐变、图片亮度蒙版、黑白反转、动态旋转。
- 设计器右侧由组件描述符生成私有属性，并增加“通用特性”区域。

待后续：

- Avalonia headless 渲染测试。
- 组件/特性描述符是否开放给插件。
- 蒙版“仅对指定控件生效”的显式绑定（目前通过层级叠加实现）。
- 资源管理窗口（当前提供“清理资源…”按钮，按引用清理未使用项）。

## 0.1 资源、字体、占位符与吸附

- **本地资源**：设计器导入图片/视频时只把原路径写入样式，不复制到插件目录；导出 ZIP 时才把被引用的本地文件收进 `assets/`。旧的 `<样式名>-assets/` 目录可通过设置页“清理资源…”移除未使用引用并删除孤立文件。
- **网络资源**：图片/视频可填写 http/https 地址，运行时会下载到缓存目录；网络资源不会写入导出包，接收方需要能访问同一地址。
- **资源管理**：设置页“资源管理…”可逐项查看引用、使用位置、文件大小与旧资源目录中的孤立文件，支持加入资源列表、移除引用和删除旧资源文件。
- **通用字体**：字体名作为所有元素共有的属性，在“通用特性”中设置；文字元素渲染时使用，留空则使用默认字体。
- **占位符**：支持 `{SplashStatus}`、`{Progress}`、`{ProgressPercent}`、`{Time}`、`{Date}`、`{DayOfWeek}`、`{Version}`、`{CodeName}`、`{PluginVersion}`、`{UserName}`、`{OS}` 等；时间类占位符在启动画面与预览中每秒刷新。网络占位符支持 `{hitokoto}` 与 `{json:https://host/api|data.text}`，按 JSON 路径取值并异步更新；命名参考 PCL 与 FancyMenu 的替换标记文档，实现为本项目自有代码。
- **吸附网格**：画布工具栏可选择关闭、1/2/4/8/10/16/32 px；关闭网格后仍保留画布中线吸附。
- **播放方式**：两挡为“内嵌播放”（Avalonia 绘制，所有平台可用）与“原生窗口播放”（独立子窗口绘制，仅 Windows，非 Windows 置灰并回退内嵌）。原生窗口不经过界面渲染管线，界面线程繁忙时画面仍持续刷新，这是两挡的真实差别；自定义样式内的媒体元素始终使用内嵌播放。启动窗口创建前会同步加载本地静态图片，减少首帧占位与图片未加载感。

## 1. 背景与目标

当前自定义样式已经支持文字、图片、图形、进度条、蒙版，但属性是平铺在
`CustomSplashElement` 上的，设计器右侧面板通过 `switch (element.Kind)` 拼装，
新增控件或新增通用外观（圆角、阴影、描边、图片蒙版等）都要同时改模型、渲染器、
设计器和序列化校验。

本方案参考 OhMyLockScreen 的「组件系统 + 特性系统」思路，目标是把自定义控件
统一成：

- **组件（Component）**：这个控件是什么，例如文字、图片、图形、进度条、蒙版。
- **特性（Feature）**：这个控件长什么样，例如圆角、透明度、旋转、描边、阴影、
  渐变、图片蒙版、动态效果。
- **样式（Style / Scene）**：一份可导入导出的画布，包含组件、画布设置与资源。

落地后：

- 所有自定义控件共享同一套通用外观能力。
- 新增控件 / 新增外观只需要注册描述符，不再改多处 `switch`。
- 旧样式文件仍然可以读取；新文件也尽量让旧版本读取时不崩。
- 设计器属性面板、渲染器、序列化校验使用同一份描述，减少不一致。

## 2. 非目标

- 不把 OhMyLockScreen 的 WinUI/UWP 代码直接搬过来。两个项目 UI 技术栈不同
  （本项目是 Avalonia），只借鉴组件/特性的组织方式。
- 不在第一阶段引入任意第三方插件动态注册组件。先做内置注册表，后续再评估开放。
- 不改变画布坐标系、拖拽缩放、吸附、ZIP 资源包等现有交互。

## 3. 现状与问题

关键文件：

- `PortedSplashScreen/Models/CustomSplashStyle.cs`
- `PortedSplashScreen/Services/CustomSplashStyleSerializer.cs`
- `PortedSplashScreen/Services/CustomSplashStyleRenderer.cs`
- `PortedSplashScreen/Services/CustomSplashStyleValues.cs`
- `PortedSplashScreen/Views/Editors/CustomStyleEditorWindow.axaml.cs`
- `PortedSplashScreen/Services/CustomSplashStyleStore.cs`

现状：

- `CustomSplashElement` 同时承载几何、组件私有属性与外观属性，语义混杂。
- `CustomSplashStyleRenderer.RenderElement` 用 `switch` 创建控件，再统一设置
  宽高、透明度、旋转；蒙版有独立的渐变/图片分支。
- 设计器 `BuildElementSettings` 用 `switch (element.Kind)` 决定显示哪些行，
  通用属性与私有属性混在一起。
- 序列化直接使用 `System.Text.Json` 序列化扁平字段，没有特性数组，
  也没有未知特性保留机制。

具体问题：

1. 给图片加圆角、给文字加背景/阴影时，需要新加字段并在渲染器里逐类型处理。
2. 新增控件必须同时改 `AllowedKinds`、渲染器、设计器、默认值、测试。
3. 特性和组件私有属性没有边界，样式文件难以演进。
4. 未来想支持特性排序、组合、插件扩展时缺少承载结构。

## 4. 目标模型

### 4.1 组件描述符

```csharp
public sealed record ComponentDescriptor(
    string Kind,                       // text / image / shape / progress / mask
    string DisplayName,                // 设计器显示名
    Func<CustomSplashElement> CreateDefault,
    IReadOnlyList<ComponentProperty> Properties);
```

`ComponentProperty` 描述组件私有属性如何读写、如何校验、用什么编辑器：

```csharp
public sealed record ComponentProperty(
    string Key,
    string DisplayName,
    PropertyEditorKind Editor,         // Text / Number / Color / Combo / Switch / ImagePicker
    Func<CustomSplashElement, object?> Get,
    Action<CustomSplashElement, object?> Set,
    Func<object?, object?>? Normalize = null);
```

组件只负责「是什么」：文字内容、字号、进度颜色、图片引用、蒙版类型等。

### 4.2 特性描述符

```csharp
public sealed record FeatureDescriptor(
    string Kind,                       // corner / opacity / rotate / shadow / outline / mask / fill
    string DisplayName,
    IReadOnlyList<FeatureProperty> Properties,
    Func<Control, ElementFeature, FeatureContext, Control> Apply);
```

特性只负责「长什么样」，按固定顺序应用，避免用户排序带来的不确定渲染：

1. `fill`：纯色 / 线性渐变 / 径向渐变填充
2. `corner`：圆角 / 裁剪形状
3. `outline`：描边
4. `shadow`：阴影
5. `mask`：渐变或图片蒙版
6. `opacity`：整体透明度
7. `rotate`：旋转

特性数据结构：

```json
{
  "kind": "shadow",
  "color": "#80000000",
  "blur": 12,
  "offsetX": 0,
  "offsetY": 4
}
```

对未知 `kind` 或未知字段，序列化层保留原始 JSON，渲染时忽略并提示，
避免新版本样式在旧版本中保存后被静默破坏。

### 4.3 元素结构

短期保持现有扁平字段，新增 `features` 数组：

```csharp
public sealed class CustomSplashElement
{
    public string Kind { get; set; }          // 组件类型，保留
    public double X { get; set; }
    public double Y { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }
    public int Layer { get; set; }

    // 组件私有属性继续保留，避免一次性破坏旧文件
    public string Text { get; set; }
    public string ImageKey { get; set; }
    // ...

    public List<ElementFeature> Features { get; set; } = [];
}
```

这样 v1 文件就是「没有 features 的 v2」，读取成本最低。

中期如果确认收益足够，再讨论是否进一步拆成：

```json
{
  "component": "text",
  "frame": { "x": 0, "y": 0, "width": 100, "height": 24, "rotation": 0, "layer": 0 },
  "props": { "text": "正在启动", "fontSize": 24 },
  "features": []
}
```

本方案不把这一步放进首轮迁移，避免一次改动过大。

## 5. 文件格式 v2

`CustomSplashStyle.CurrentSchemaVersion` 从 `1` 升到 `2`。

```json
{
  "schemaVersion": 2,
  "id": "abc123",
  "name": "我的启动画面",
  "width": 640,
  "height": 400,
  "backgroundColor": "#FF101010",
  "cornerRadius": 12,
  "backgroundImage": "assets/bg.png",
  "images": ["assets/bg.png", "assets/logo.png"],
  "elements": [
    {
      "kind": "text",
      "x": 48,
      "y": 48,
      "width": 320,
      "height": 40,
      "layer": 0,
      "text": "正在启动 {Version}",
      "fontSize": 24,
      "foreground": "#FFFFFFFF",
      "features": [
        { "kind": "opacity", "value": 1 },
        { "kind": "rotate", "angle": 0 },
        { "kind": "shadow", "color": "#80000000", "blur": 12, "offsetX": 0, "offsetY": 4 }
      ]
    },
    {
      "kind": "image",
      "x": 48,
      "y": 120,
      "width": 120,
      "height": 120,
      "imageKey": "assets/logo.png",
      "stretch": "Uniform",
      "features": [
        { "kind": "corner", "radius": 16 }
      ]
    }
  ]
}
```

### 5.1 兼容策略

- 读取：
  - `schemaVersion` 缺失或为 1：按 v1 读取，在内存中把旧字段映射为特性。
  - `schemaVersion` 为 2：正常读取。
  - 更高版本：尽量读取已知字段，未知字段保留，给出提示。
- 写入：
  - 默认写 v2。
  - 同时继续写旧的扁平外观字段（`rotation`、`opacity`、`cornerRadius`、
    `maskShape` 等）作为派生字段。这样旧版本插件读到 v2 文件时，
    会忽略 `features`，仍能按扁平字段渲染。
  - 读取时以 `features` 为准；如果 `features` 缺失，则从扁平字段派生。
- 未知组件 / 未知特性：
  - 反序列化保留原始 JSON（`JsonExtensionData` 或 `JsonElement` 原样保存）。
  - 设计器显示「当前版本不支持」占位，不自动删除。
  - 重新保存时原样写回，避免跨版本编辑丢数据。

### 5.2 v1 → v2 映射表

| v1 字段 | v2 位置 | 说明 |
| --- | --- | --- |
| `rotation` | `features[] rotate.angle` | 保留扁平字段 |
| `opacity` | `features[] opacity.value` | 保留扁平字段 |
| `cornerRadius` | `features[] corner.radius` | 图形/进度/蒙版/图片通用 |
| `maskShape` | `features[] mask.mode` | `Linear` / `Radial` |
| `maskAngle` | `features[] mask.angle` | 线性蒙版角度 |
| `maskEndColor` | `features[] mask.endColor` | 渐变结束色 |
| `maskAnimate` | `features[] mask.animate` | 动态旋转 |
| `maskInvert` | `features[] mask.invert` | 图片蒙版黑白反转 |
| `imageKey`（kind=mask） | `features[] mask.imageKey` | 组件私有字段保留，供旧版读取 |
| `stretch` | 组件属性 | 图片填充方式仍属于图片组件 |

映射函数建议放在 `CustomSplashStyleMigration`，纯逻辑、可单测。

## 6. 渲染管线

目标管线：

```text
ComponentDescriptor.CreateDefault / 反序列化元素
        ↓
ComponentRenderer.Create(element)         // 文字/图片/图形/进度/蒙版基础控件
        ↓
FeaturePipeline.Apply(control, features)  // 固定顺序应用特性
        ↓
设置 Width / Height / Opacity / RenderTransform / IsHitTestVisible
        ↓
交给 Canvas 摆放
```

特性应用约定：

- `corner`：优先设置控件自身的 `Clip`（`RectangleGeometry` / `EllipseGeometry`）；
  对 `Image` 等不支持圆角的控件，包一层 `Border` 并裁剪。
- `outline` / `shadow`：用 `Border` 包装，避免每个控件类型重复实现。
- `mask`：
  - 线性/径向：`Rectangle` + `LinearGradientBrush` / `RadialGradientBrush`。
  - 图片：把静态位图按亮度转成 alpha 位图，作为 `OpacityMask`；
    结果按 `(imageKey, invert, width, height)` 缓存，避免每次重建都做像素转换。
  - 动态：使用 `DispatcherTimer` 推进角度（已修复 `Animation.RunAsync`
    对 `RotateTransform` 强转 `Visual` 的崩溃）。
- `fill`：文字/图形的前景色、图片占位块等可以统一走填充特性；
  `Tile` 仅对静态图片生效，动态媒体回退为普通填充。
- 特性不改变组件的命中测试；设计器 wrapper 仍负责拖拽与缩放。

## 7. 设计器改造

### 7.1 属性面板

把 `BuildElementSettings` 的 `switch` 拆成三段：

1. **通用几何**：X / Y / 宽 / 高 / 层级（所有控件一致）。
2. **组件属性**：由 `ComponentDescriptor.Properties` 生成。
3. **特性列表**：由 `FeatureRegistry` 生成，支持添加、删除、启用/禁用；
   首轮按固定顺序显示，不开放拖拽排序。

建议抽出：

```csharp
public interface IPropertyEditorFactory
{
    Control Create(ComponentProperty property, CustomSplashElement element);
    Control Create(FeatureProperty property, ElementFeature feature);
}
```

现有 `AddNumberRow` / `AddColorRow` / `AddSwitchRow` / `AddImageKeyRow` 可以保留，
只是从 `switch` 中移动到描述符的 `Editor` 映射里。

### 7.2 特性添加菜单

右侧「特性」区域提供一个「添加特性」按钮，只显示当前组件支持的特性：

- 所有组件：透明度、旋转、圆角、描边、阴影、蒙版。
- 文字：可额外加背景填充。
- 图片：填充方式仍属于组件属性，不作为特性重复。

### 7.3 设计器预览

设计器继续使用 `EnableAnimations = false`，避免每帧重建时残留定时器；
真实启动画面使用 `EnableAnimations = true`。图片蒙版的亮度转换在设计器中也要执行，
否则看不到效果。

## 8. 分阶段实施

### Phase 0：描述符与面板，不改文件格式

- 新增 `ComponentDescriptor`、`FeatureDescriptor`、`FeatureRegistry`（内部）。
- 把现有 `switch` 的默认值、属性行迁移到描述符。
- 不新增字段，不改变 JSON。
- 验收：现有样式渲染结果不变；208+ 项测试仍通过。

### Phase 1：通用特性先落地

- 给所有控件补齐：圆角、描边、阴影、蒙版（如果尚未支持）。
- 渲染器先按 `element.Kind` 分支，再统一调用特性应用函数。
- 设计器增加「特性」区域。
- 验收：文字、图片、图形、进度条都能加圆角/阴影/描边；样式文件仍是 v1。

### Phase 2：v2 双读双写

- `SchemaVersion = 2`，新增 `features`。
- 读取 v1 -> 内存特性；写入 v2 时同时写扁平派生字段。
- 增加 `CustomSplashStyleMigration` 与兼容测试。
- 验收：v1 文件可读可写；v2 文件在旧版读取时不崩、外观基本一致。

### Phase 3：渲染器特性链

- 用 `ComponentRenderer` + `FeaturePipeline` 替换 `RenderElement` 的大 `switch`。
- 引入 headless 渲染测试（见第 10 节）。
- 验收：同一组样式在重构前后控件树关键属性一致。

### Phase 4：扩展性与文档

- 评估是否把 `ComponentDescriptor` / `FeatureDescriptor` 开放给插件。
- 在 README / docs 中补充组件与特性列表、样式文件 v2 说明。
- 增加示例样式包。

## 9. 风险与对策

| 风险 | 对策 |
| --- | --- |
| 一次改动过大，回归难定位 | 按 Phase 0~4 分批提交，每阶段保持可构建、可测试 |
| v2 文件在旧版插件中丢特性 | 写 v2 时保留扁平派生字段；旧版忽略未知 `features` |
| 未知特性被旧版覆盖丢失 | 未知特性原样保留；设计器提示不支持 |
| 特性顺序不确定导致渲染差异 | 固定语义顺序，不开放任意排序 |
| 图片蒙版像素转换卡顿 | 按图片 + 反转 + 尺寸缓存；设计器与启动画面共用缓存 |
| Avalonia headless 测试增加依赖 | 只给测试项目加包，主项目不引入 |
| 组件/特性描述与渲染器再次分叉 | 描述符只描述数据，渲染行为集中在 `FeaturePipeline`，用测试覆盖 |

## 10. 测试计划

纯逻辑测试（现有测试项目）：

- 组件描述符：每个 `Kind` 都有默认值，默认值能通过 `Validate`。
- 特性归一化：圆角、透明度、旋转、阴影偏移、蒙版角度的边界值。
- v1 -> v2 迁移：每个旧字段都映射到对应特性；未知字段保留。
- v2 -> v1 兼容：写入的扁平派生字段与 `features` 一致。
- 未知组件 / 未知特性：读取不抛异常、保存不丢失。
- ZIP 样式包：含特性、含图片蒙版、缺失资源、目录穿越等边界。
- 图片蒙版亮度：纯黑/纯白/灰/纯色/透明/半透明/反转（已覆盖）。

Avalonia headless 测试（建议新增 `PortedSplashScreen.Tests.Headless` 或同项目加包）：

- 渲染 `text + shadow + corner`，断言控件树中存在 `Border` 且 `BoxShadow` 非空。
- 图片蒙版：断言 `OpacityMask` 为 `ImageBrush`，且生成位图尺寸正确。
- 动态蒙版：断言创建了定时器且释放后停止（可通过可注入时钟/工厂验证）。
- 圆角画布：断言根 `Canvas.Clip` 为 `RectangleGeometry` 且半径正确。

手工验收：

- 设计器：所有控件都能添加/删除特性；属性修改实时预览。
- 拖拽、缩放、旋转、吸附、撤销/重做不回退。
- 保存后关闭无“未保存”误报；有改动时关闭会询问。
- 导入/导出 ZIP 后图片、视频、蒙版资源完整。
- 旧样式文件在升级后打开、保存、再次启动显示一致。

## 11. 借鉴 OhMyLockScreen 的具体点

- **组件树与组件设置分离**：场景由组件节点组成，组件只关心自身数据与设置面板。
- **特性/装饰链**：外观通过可组合的特性应用，而不是在每个组件里重复写样式分支。
- **场景包与资源**：场景导出时把引用资源一起打包，导入时恢复引用。
- **编辑态与运行态分离**：编辑态使用占位/预览数据，运行态使用真实服务。

本次设计器改版只借鉴其“组件库 + 图层面板”的信息组织方式（组件分类、图层顺序、选中属性分区），
布局、配色、图标与交互实现均为本项目自有代码，未复制 OhMyLockScreen 的界面素材或 XAML。
如需进一步接近其视觉效果，应先确认具体素材的许可证，避免直接复用其图标、截图或品牌元素。

本项目只借鉴上述设计思路；具体类型、序列化与渲染实现按 Avalonia 与现有
`CustomSplashStyle` 兼容需求重新设计。OhMyLockScreen 与本项目同为 GPLv3，
若后续需要直接复用代码片段，会在对应文件与 README 中注明来源与许可。

## 12. 待确认问题

1. 特性是否允许用户调整顺序？当前建议固定顺序。
2. 是否需要在首轮就支持“仅对指定控件生效”的蒙版绑定？
   当前建议先用层级（放在哪些控件上方）实现，后续再加显式绑定。
3. 是否接受在 v2 写入时保留扁平派生字段（文件稍大，但旧版兼容更好）？
4. 是否把组件/特性描述符开放为插件 API？建议 Phase 4 再评估。
