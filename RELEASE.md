# NeedMeYet? v0.38.8

A new approval or question can interrupt a manual NEXT selection once when the earlier request has a confirmed return. Delayed copies of the earlier request do not keep taking focus. Ambiguous and overlapping evidence is handled conservatively.

## Public build

This release uses the v0.38.8 monitoring logic and B bear artwork. The source badge uses plain text, legacy vendor logo drawing code was removed, and offline examples use neutral labels. The public build produces NeedMeYet.exe. It is a separate build with its own checksum.

The repository contains the panel source, icon, manifest and offline build command. It excludes local event writers, the privileged host publisher, private test infrastructure, deployment history and all user state. See the README for coverage limits.

## Verification

The separate public build passed the model self-test, preview rendering and an isolated LIVE launch and close. Local regression suites passed 2,369 core checks, 369 navigation checks and 304 reliability checks. The selection replay passed 102 cases with 5,256 assertions. These use synthetic inputs and intercepted navigation. They do not demonstrate real account coverage, naturally occurring approvals, uninterrupted operation over long periods or compatibility with every desktop client.

## 简体中文

修复手动翻卡后，同一会话里新到的审批或提问可能被误判为旧请求重复记录的问题。已有请求确认返回且证据充分时，新提醒优先显示一次。重复同步不会反复抢回选中项。

公开版使用文字来源标签和通用演示标题，保留 B 版小熊。独立构建的程序与原安装包哈希不同。测试使用合成数据，不保证真实审批一定出现或长期运行稳定。
