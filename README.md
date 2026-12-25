<div align="center">

<img src="YaoRen.Plugin/icon.png" width="96" height="96" alt="摇人器"/>

# 摇人器 YaoRen

**课堂随机抽人插件 · 基于 ClassIsland 2.x**

摇一摇，今天谁回答问题？

[![Release](https://img.shields.io/github/v/release/fengjian868/YaoRen?style=flat-square&color=%236c5ce7&label=%E6%9C%80%E6%96%B0%E7%89%88)](https://github.com/fengjian868/YaoRen/releases/latest)
[![CI](https://img.shields.io/github/actions/workflow/status/fengjian868/YaoRen/build-cipx.yml?style=flat-square&label=CIPX%20%E6%9E%84%E5%BB%BA)](https://github.com/fengjian868/YaoRen/actions/workflows/build-cipx.yml)
[![下载量](https://img.shields.io/github/downloads/fengjian868/YaoRen/total?style=flat-square&label=%E4%B8%8B%E8%BD%BD%E9%87%8F)](https://github.com/fengjian868/YaoRen/releases)
[![License](https://img.shields.io/badge/License-GPLv3-blue?style=flat-square)](LICENSE)

</div>

---

## 简介

摇人器（YaoRen）是一个为课堂场景设计的 [ClassIsland](https://github.com/ClassIsland/ClassIsland) 抽人插件，使用 .NET 10 与 Avalonia UI 构建，与 ClassIsland 的课程表、科目和提醒系统深度联动。

点名不只是随机数：摇人器综合**手动权重、最近抽中记录、本轮不重复规则**动态计算每个学生的抽取概率，随机数直接取自操作系统熵源（`RandomNumberGenerator`），让课堂抽人既公平又有趣。

## 功能特性

### 🎯 随机抽人

- **一键摇人**：点击悬浮摇人球、设置页「立即试抽」或 URI 即可抽取 1~10 人；
- **两种抽取模式**：
  - **加权公平**：手动权重 × 最近抽中降权（最近 1 人 ×0，之后 ×0.5 / ×0.25 / ×0.125），避免连抽同一人，又不会退化成死板的轮流；
  - **本轮不重复**：抽中的人本轮不再出现，抽完一轮自动开新一轮；
- **灵活筛选**：按性别（男 / 女）、分组抽取，支持排除请假或免抽的学生；
- **课间禁用**：非上课时间自动禁用所有抽取入口，防止误触发。

### 📋 名单与导入分析

- **多格式导入**：`.xlsx` / `.xls` / `.txt` / `.csv` / SecRandom `.json`；
- **导入即分析**：可视化预览 + 自动报告（总人数、男女比例、去重、无法识别行）；
- **多名单管理**：新建 / 重命名 / 删除 / CSV 导出，可视化编辑姓名、分组、权重与性别；
- **权重语法**：名单里写 `张三 *2` 表示权重 ×2（更容易被抽到），`#` 开头的行作为注释。

### 🗓️ 课程联动（读取 CI 课程表）

- **按科目自动切换名单**：把 ClassIsland 档案里的科目绑定到名单，上课时检测当前科目自动切换；
- **换课自动重置**：每次换课自动清空本轮与最近抽中记录；
- **无绑定回退**：没有绑定命中的科目自动回退到默认名单。

### 📢 结果展示

- **双通道展示**：ClassIsland 提醒（遮罩）+ 独立结果窗口（滚动点名动画后定格，自动关闭），可任选或同开；
- **语音播报**：通过 ClassIsland 语音服务朗读抽中者，支持自定义播报前后文本；
- **悬浮摇人球**：常驻屏幕的小圆钮，点击摇人、拖动换位（位置记忆）、拖动不误触。

### 💾 历史记录

- 每次抽取自动记录时间、名单、科目与抽中者（按月存储）；
- **统计**：近 30 天抽中次数排行，谁还没被抽到一目了然；
- **CSV 导出**：一键导出全部历史。

### 🔗 URI 调用

可用于快捷方式、自动化或其他插件联动：

```text
classisland://plugins/YaoRen/Pick?count=1                抽 1 人
classisland://plugins/YaoRen/Pick?count=3                抽 3 人
classisland://plugins/YaoRen/Pick?count=2&gender=male    抽 2 名男生
classisland://plugins/YaoRen/Pick?gender=female          抽 1 名女生
```

## 安装

1. 打开 ClassIsland（2.1.1 及以上）→ **插件市场**，搜索 **摇人器** 安装；
2. 或到 [Releases](https://github.com/fengjian868/YaoRen/releases/latest) 下载 `YaoRen.Plugin.cipx` 手动安装（下载后请核对文件 MD5）；
3. 打开 **应用设置 → 摇人器**，导入名单即可开始使用。

## 名单格式示例

### Excel 名单（`.xlsx` / `.xls`）

> 默认读第一个工作表，姓名列 / 性别列 / 标题行在导入对话框中指定，旧版 `.xls` 中文编码自动处理。

| 学号 | 姓名 | 性别 |
| ---- | ---- | ---- |
| 1    | 张三 | 男   |
| 2    | 李四 | 女   |

### 文本名单（`.txt`）

> 空行与 `#` 注释跳过，姓名用空格 / 逗号 / 顿号 / 换行分隔均可。

```text
# 三组名单
张三 李四
王五、赵六
钱七 *2
```

### CSV 名单（`.csv`）

```csv
1,张三,男
2,李四,女
3,王五,男
```

### SecRandom 名单（`.json`）

```json
{
  "张三": { "gender": "男" },
  "李四": { "gender": "女" }
}
```

## 快速上手

1. **导入名单**：设置页「导入名单」选择你的班级名单，确认分析报告；
2. **绑定科目**（可选）：在「科目绑定」里把科目绑到对应名单，开启「按科目自动切换名单」；
3. **开始摇人**：开启悬浮球，或点击「立即试抽」；
4. **按需调整**：抽取模式、展示渠道、语音播报都在设置页里。

## 下载

- **正式版**：[Releases](https://github.com/fengjian868/YaoRen/releases/latest) 获取 `YaoRen.Plugin.cipx`（附 MD5 校验文件）；
- **开发版**：[Actions 构建摘要](https://github.com/fengjian868/YaoRen/actions/workflows/build-cipx.yml) 每次提交自动构建，摘要页提供 GitHub Actions / Nightly.link / GhProxy 多种下载入口。

## 开发与构建

```bash
git clone https://github.com/fengjian868/YaoRen.git
cd YaoRen
dotnet build YaoRen.Plugin/YaoRen.Plugin.csproj -c Release
```

调试请按 [ClassIsland 插件开发文档](https://docs.classisland.tech/dev/get-started/development-plugins.html) 配置宿主环境；本地打包运行 `./scripts/Package-Release.ps1 -Version <x.x.x.x>`（Windows）。推送 `x.x.x.x` 格式的 tag 后 CI 会自动构建 cipx 并创建 GitHub Release。

## 反馈与贡献

- 问题与建议请提交 [Issue](https://github.com/fengjian868/YaoRen/issues)，尽量附上复现步骤、版本号与日志；
- 欢迎 PR 参与功能开发与修复。

## 致谢

参考与借鉴了以下优秀的同类项目：

- [IslandCaller](https://github.com/HickoryTrail/IslandCaller) —— 名单档案与课程联动架构
- [RandomPicker](https://github.com/Gordonynh/RandomPicker) —— 最近抽中降权算法
- [SecRandom](https://github.com/SECTL/SecRandom) —— 功能设计思路

## 许可

本项目使用 [GPL-3.0](YaoRen.Plugin/LICENSE) 许可证开源。
