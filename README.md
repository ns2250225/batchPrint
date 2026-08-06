# 批量打印助手 (BatchPrint)

基于 **PRD.md** 完整实现的 Windows 批量打印桌面应用（C# / .NET 8 / WPF）。

## 快速使用

- **发布版（推荐，零依赖）**：把 `dist` 文件夹中的 **`BatchPrint.exe`（主程序）+ `BatchPrint.Worker.exe`（Office/LibreOffice 转换子进程）** 一起发给对方（放在**同一文件夹**），两者均自包含单文件（已内嵌 .NET 8 运行时与原生库），**目标机器无需安装任何环境**，双击即用（需 Windows x64）。
- **开发版**：需 .NET 8 SDK；`dotnet run --project src\BatchPrint.App`。
- **可选功能依赖**：Office 文档（.docx/.xlsx/.pptx）转换需目标机器安装 Microsoft Office 或 LibreOffice，未安装时会提示"未检测到"，其余功能不受影响。

## 功能总览（对照 PRD）

| 模块 | 说明 | 对应 PRD |
| ---- | ---- | ---- |
| 文件导入 | PDF / Word / Excel / PowerPoint / 图片 / TXT / CSV，拖拽导入、文件夹扫描、自然排序、智能模板 | §12 / §13 |
| 打印参数 | 逐文件设置：打印机、份数、页码、单双面、彩色、纸张、纸盒、方向、缩放、N-up、质量、DPI、水印、页眉页脚、手动双面 | §15 |
| 打印机 | 枚举、状态、能力检测（PrintCapabilities）、默认打印机、驱动属性窗口、测试页 | §14 |
| 任务规划 | 相同参数合并 / 不同参数拆分、独立任务、分组、暂停点、纸张估算 | §18 / §20 |
| 静默打印 | XPS + PrintTicket 直送 Spooler，不弹系统打印窗口，记录 Windows Job ID | §20.2 |
| 队列管理 | 状态轮询、暂停、恢复、取消、自动重试（5/15/60 秒） | §21 / §22 |
| PDF 引擎 | PDFium 渲染、缩略图、页面旋转、密码、栅格化打印 | §17 |
| Office 转换 | Microsoft Office COM（Worker 子进程隔离）→ LibreOffice Headless 回退 → 应用内处理（图片/TXT/CSV） | §16 |
| 图片处理 | 解码（webp/HEIC/TIFF 多页/GIF）、证件照排版、联系表、多图拼版、灰度/二值化 | §7.5 |
| TXT 处理 | 编码识别（UTF-8/UTF-16/GBK/Big5）、分页、行号、Markdown 基础样式 | §7.6 |
| 模板 | 6 个内置模板 + 自定义模板 + 智能规则（文件名包含/类型） | §23 |
| 历史 | SQLite 保存任务、重新打开、文件变化检测 | §24 |
| 设置 | 转换模式、打印顺序、自动重试、缓存清理、LibreOffice 路径 | §25 / §16.3 |

## 项目结构

```
BatchPrint.sln
├── src/BatchPrint.Core        领域模型、枚举、任务规划引擎、页码/编码/哈希工具、服务接口
├── src/BatchPrint.Printing    System.Printing 封装：发现、能力、PrintTicket、静默提交、队列监控
├── src/BatchPrint.Pdf         PDFium 渲染（内存加载）、SkiaSharp 生成 PDF、N-up 打印渲染管线
├── src/BatchPrint.Imaging     图片解码（SkiaSharp/GDI+/WIC）、拼版、证件照、联系表
├── src/BatchPrint.Office      Office COM 检测与转换（Word/Excel/PowerPoint）
├── src/BatchPrint.LibreOffice soffice 检测与 Headless 转换（独立用户配置、超时管理）
├── src/BatchPrint.Persistence SQLite（设置/模板/历史）、缓存与临时目录管理
├── src/BatchPrint.Worker      转换子进程（Office 自动化隔离，JSON 协议）
├── src/BatchPrint.App         WPF 主程序（首页/工作台/队列/打印机/模板/历史/设置）
└── tests/SmokeTest            端到端冒烟测试（含真实静默打印提交验证）
```

## 构建

```powershell
# 依赖使用国内源（华为云 NuGet 镜像），已配置于 src/NuGet.Config 与用户级配置
dotnet restore BatchPrint.sln
dotnet build BatchPrint.sln -c Debug
# 冒烟测试（无需打印机即可验证核心链路；本机有打印机时第 10 组会真实提交）
dotnet run --project tests/SmokeTest
```

- 需要 .NET 8 SDK（8.0.408 已验证）。
- 打印功能要求 Windows 10/11 且打印服务运行。
- Office 转换要求本机安装 Microsoft Office 或 LibreOffice；两者都缺时 Office 文件无法转换（PDF/图片/TXT 不受影响）。

## 关键设计

- **中文路径安全**：PDFium 通过内存加载文档，规避非 ASCII 路径编码问题。
- **静默打印**：`XpsDocumentWriter.Write(FixedDocument, PrintTicket)` 直送 Spooler，无系统打印窗口；提交后轮询队列匹配 Windows Job ID（真实打印机可获取；瞬时虚拟打印机返回 -1 由队列监控兜底）。
- **Office 隔离**：所有 Office COM 自动化在 `BatchPrint.Worker.exe` 子进程执行，主进程不接触 COM，避免 Office 崩溃拖垮应用（PRD 16.4）。
- **数据本地**：文件不上传；日志不含文档正文（PRD 33）。
