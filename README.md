# h3sed-cs

《英雄无敌3》存档编辑器 h3sed 的 C# (.NET) 移植，只做 Windows 版。解析与写回跟 Python 原版
逐字段、逐字节一致；界面用 WinForms，控件尺寸一律按显示器 DPI 相对计算。

需求条目、实现位置、城镇建筑位号的校准过程、回归脚本清单和踩过的坑都写在
docs/需求与实现对照.md。改功能前先看那份文档，改完按它的 V-03 清单回归。

    src/H3sed.Core        存档解析与写回、游戏数据表、导出、翻译层
    src/H3sed.Gui         图形界面（WinForms），含 BuildingGraphView 自绘控件
    src/H3sed.Cli         命令行工具 h3sed-cs
    src/H3sed.Core/Data   h3data.json（游戏数据）、h3data_zh.names（数据名中文对照）
    etc/i18n              翻译模板 h3sed.pot 与各语言 .po
    docs                  需求对照文档、界面效果图

## 构建

仓库根有 global.json，把 SDK 钉在 9.0.103 且 rollForward=disable，命令行构建走 H3sed.sln：

    dotnet build H3sed.sln

H3sed.slnx 要 SDK 9.0.200 以上才读得了，用 9.0.103 时别拿它构建。产出：

    src\H3sed.Gui\bin\Debug\net9.0-windows\H3sed.Gui.exe
    src\H3sed.Cli\bin\Debug\net9.0-windows\H3sed.Cli.exe

翻译文件（etc\i18n）与 h3data_zh.names 会随构建复制到输出目录的 i18n\，改了翻译
必须重新构建才会生效；只想临时改词，可以直接改输出目录里的副本，见下面「翻译」。

## 图形界面

    H3sed.Gui.exe [SAVEGAME]        双击打开，或带存档路径启动

工具栏三个按钮：打开、保存、另存为。下面依次是地图信息区（地图名、游戏版本、可滚动的
地图描述）、左侧列表、右侧编辑器、底部状态栏。没打开存档时这些区域也显示，只是内容为空。

左侧列表用「英雄」「城镇」两个页签切换。英雄列表列出姓名、阵营、等级、攻击、防御、力量、
知识、移动力(剩余/总)、魔力、状态；城镇列表列出城镇、阵营、类型、位置。点表头排序；
点「阵营」表头弹出复选框筛选（与 Excel 的列筛选一致），勾完立刻生效，弹窗里有全选、
清空、确定，筛选生效时表头带 ▾ 标记。改过的行黄底标示。

右侧英雄页签七个，全部可编辑：

    概况    姓名、阵营、状态、位置、传记（只读）
    属性    攻击、防御、力量、知识、等级与经验值（含按等级/按经验值互算，与原版一致）、
            魔力、移动力、战争机器（弩车或大炮下拉）
    技能    每行一个技能，等级下拉（初级/中级/高级），行末 ... 菜单可以换技能或删行，
            另有上移、下移、删除，底部选技能点添加
    军队    7 个槽位，每行是 编号、生物下拉、... 菜单、数量，支持上移、下移、删除；
            ... 菜单按阵营列出可换的兵种，也能把这一格清掉
    装备    头盔到侧槽 5 共 14 格，下拉按槽位类别过滤（侧槽含卷轴）；改戴头盔等会按
            神器加成重算主属性（与原版规则一致）；组合宝物需要的槽位已被占用时该条目禁用
    背包    64 格神器下拉，三列复选框列表；下拉里组合宝物带（组合宝物）标注；
            行菜单可以在装备栏与背包之间互送、拆解组合宝物，送出后占用的装备格随之释放
    法术    多列复选框，全选、清空

城镇页签三个：概况（名称、阵营、类型、位置、驻守与访问英雄，只读）、军队（编辑驻军，
用的是英雄军队那个编辑器）、建筑。建筑页是这一版独有的，Python 版没有读建筑字段。

一棵带复选框的树画出该阵营能建的全部建筑，按前置依赖分层，前置在上、后置在下。勾选会把
这个建筑连同它还缺的前置一起建起来；取消会把它和建在它上面的那些一起拆掉；两种情况都在
状态栏列出连带改动的名字。没建且前置不全的行在后面注明（需要：某某）。被上级替代的档位
（比如已经有 4 级魔法行会时的 1-3 级）按已建打勾，单独取消会被拒绝并提示先拆上级。选中
一行时，右侧因果图画出到这一级为止的建造链，从最底层前置指到选中项，已建与未建用不同颜色
的框，实线虚线的含义写在图例里。存档里置了位但数据表里没有的位号也会以编号条目列出来，
不会看不见。

已建标志存在城镇记录的位掩码里（通用建筑 0-18，城镇专属 19-28，兵种巢穴 30-43），位号是拿
I:\games\Heroes3\Games\test_town 这类逐日建造的真实存档一个个校准出来的，对照表和推导
过程见 docs/需求与实现对照.md 第 5 节。存档版本太老、建筑字段读不出来的，整棵树禁用并提示。

状态栏显示当前存档的保存时间（yyyy-MM-dd HH:mm）和文件大小。保存时自动留每日备份，
与原版规则相同。

窗口大小位置、左右分隔条、两个列表的每一列列宽都会记住，退出后写进

    %APPDATA%\h3sed\gui.settings        （H3SED_SETTINGS_PATH 可以改这个路径）

第一次启动没有配置文件时用 1024x768。所有控件尺寸走 DPI 缩放，高分屏下不会缩成一团。

## 命令行

    h3sed-cs info SAVEGAME...                         显示存档信息
    h3sed-cs export SAVEGAME... [-f fmt] [-s TEXT] [-o FILE]
                                                    导出英雄数据，fmt 取 csv、html、json、yaml，
                                                    默认 yaml；-s 按条件筛英雄，写法像 skill=Luck
    h3sed-cs set SAVEGAME -h HERO -f F=V [-s TEXT]   改数值并写回，例如 attack=25（原版没有的补充命令）
    h3sed-cs dump SAVEGAME... [-o FILE]              导出整份存档的确定性 JSON，用来跟 Python 版比对
    h3sed-cs langs                                    列出可用语言和已挂载的翻译文件
    h3sed-cs i18n extract [-o FILE]                   从源码生成翻译模板
    h3sed-cs i18n update [FILE...]                    把新文案并入 .po，保留已有译文

    --lang CODE       界面语言（en、zh）
    --po FILE         额外挂载一个翻译文件（.po 或 .mo），同语言后挂载的条目覆盖先前的

set 能改的字段：attack、defense、power、knowledge、level、exp、mana_left、movement_left、
movement_total、spellbook、ballista、ammo、tent。改主属性时基础值和游戏内显示值一起改，
跟原版界面里的改法一致。字段名写错会把可选项全部列出来。

## 翻译

分两层，互不混用。

界面文案（列名、菜单、提示）以英文原文作标识，写在代码里时套一层函数：

    StatusLabel.Text = I18n.T("Failed to save");
    Console.Error.WriteLine(I18n.TF("Wrote {0} of {1} bytes", path, size));

程序按系统界面语言自动选翻译（中文系统走 zh），没有对应文件就退回英文。翻译文件按下列
顺序搜索，先找到的生效：

    1. 环境变量 H3SED_I18N 指定的目录（多个用路径分隔符分开）
    2. 程序目录下的 i18n\
    3. 程序目录下的 etc\i18n\
    4. 程序上一级目录的 i18n\

语言代码取自文件名，形如 h3sed.zh-cn.po（文件头写 Language: zh-cn），支持 .po 和 .mo。
新增一门语言：

    h3sed-cs i18n extract
    copy etc\i18n\h3sed.pot etc\i18n\h3sed.de.po
    h3sed-cs i18n update etc\i18n\h3sed.de.po

然后编辑那个 .po 逐条填 msgstr，留空的条目自动显示英文。改完必须重新构建，把 etc\i18n
拷到输出目录才生效。

生物、法术、技能、城镇、阵营、宝物、建筑、槽位名、战争机器这些游戏里的名字不走 .po，走
src/H3sed.Core/Data/h3data_zh.names：UTF-8 文本，每行「类别 TAB 英文key TAB 中文」，
行首井号是注释。现在 783 行，按类别分布是 artifact 227、building 211、creature 189、
spell 70、skill 30、town 12、slotgroup 10、slot 9、faction 8、machine 6、title 4、
skilllevel 3。它作为嵌入资源发布，同时输出目录的 i18n\h3data_zh.names 或 H3SED_I18N
目录里的同名文件会覆盖内置内容，改译名不用重新编译。

模型值永远是英文：存档里的编号、Ids、装备槽、类别比较都用英文 key，翻译只覆盖显示层。
I18n.T 没命中时回退 DataNames.Display。同一个英文 key 可能属于多个类别（Inferno 既是
法术「地狱烈火」又是城镇「地狱」），知道类别的地方一律走 I18n.TC(类别, key) 或
DataNames.Display(类别, key)，先查该类别的表再退全局。反查（把中文填回模型值）也只按类别
反查，全局反查有歧义，例如「幸运术」可能是 Luck 也可能是 Fortune。

两条约定：.po 里只放界面文案，数据名以 names 为准，两边都写就会出现一处中文一处英文；
导出文件（csv/json/yaml）的字段名属于数据键，不参与翻译。翻译改完可以跑三方对照检查
（C# 的 po、Python 的 h3sed.zh.po、names 按 key 对齐），数据名对不上就是缺陷，界面措辞
两边不同是允许的。脚本是 work\po_names_audit.py。

## 自动化测试钩子

只在 --selftest / --screenshot 下生效，用于无界面回归：

    H3sed.Gui.exe --selftest SAVEGAME         无窗口建全部界面并读档，退出码 0 即通过
    H3sed.Gui.exe --screenshot PNG SAVEGAME   把窗口移到屏幕外真实渲染后存图

    H3SED_TEST_ALL=path         跑一遍覆盖所有编辑区的批量修改并另存
    H3SED_TEST_SAVE=path        改攻击力 +3、应用、另存
    H3SED_DRIVE_EDIT            驱动全部编辑器并写盘
    H3SED_ROW_MENUS             构建技能、军队、装备、背包四个行菜单并执行动作
    H3SED_BALLISTA_TEST         弩车或大炮下拉与未知值保留
    H3SED_INV_POOL              背包池数量、组合宝物标注、显示与存储映射往返
    H3SED_MENU_LABELS           打印四个行菜单的全部标签
    H3SED_EQUIP_GUARD           组合宝物装备校验四个用例（拒绝、禁用、菜单拒绝、释放）
    H3SED_TOWN_TREE=N           建第 N 个城镇的建筑树并打印（只接城镇序号）
    H3SED_TOWN_BUILD / _PREQ / _CLICK / _GRAPH
                                勾一个建筑写盘、只勾前置、点选节点、取因果图数据，值写成
                                「城镇序号:建筑位号」，要跑多条就用分号隔开
    H3SED_TOWN_DUMP=1           打印当前城镇读到的建筑掩码等原始数据
    H3SED_SHOT_TAB=N  _HERO=N  _TOWN=N  _SORT=N  _FACTION=阵营名  _SIZE=宽x高
                                指定截图的页签、选中第几个英雄或城镇、按哪列排、只留某阵营、窗口尺寸
    H3SED_SHOT_GRAPH=路径,宽,高,横滚,纵滚
                                把因果图单独画进一个文件，能看到拖过滚动条之后的效果
    H3SED_SETTINGS_PATH=path    换配置文件位置
    H3SED_DIAG_FILE=path        诊断信息按 UTF-8 写文件（控制台代码页会乱码）

## 回归与验证

自动化回归脚本在开发工作目录的 work\ 下（不在本仓库），入口是 work\reg_all.py，
一次跑完所有套件并把汇总写到 work\reg_all.txt。里面有：

    verify_final_run.py   驱动全部英雄编辑器加城镇各页与建筑页，写盘后读回比对
    verify_geom_run.py    建筑因果图的 9 个几何用例
    batch_verify.py       跟 Python 版逐字段比对一整个目录的存档
    poempty.py            数 .po 里的空译文
    po_names_audit.py     po 与 names、Python 版三方译名对照
    chk_names.py          names 里建筑名是否齐全

最近一次全量结果（2026-11-03，HEAD d9326f4）：编译 0 警告 0 错误；8 组界面回归全部
rc=0 且 bad=0，其中改建筑的用例确认勾选建筑真的写进了 built 掩码；batch_verify 对
I:\games\Heroes3\Games 根目录 12 个存档和 test_town 12 个存档逐字段比对全部 OK；
CLI 的 info、export（csv、html、json、yaml、带 -s）、langs、dump、set 全部 rc=0 且
没有告警行；set attack=25 之后重新读回，整份存档只有那个英雄的两个攻击力字段变化；
i18n extract 出来的 pot 与仓库里的一致；zh-cn.po 空译文 0；names 缺的建筑名 0 条。
写盘类测试一律要求重新打开读回比对，只看内存状态不算通过。

只有窗口几何和列宽的记忆没法在无界面环境验（--settings-test 和 --screenshot 在没有交互
桌面的环境会卡住），那一条靠本机启动核对。

两个曾经踩过的编号坑，改代码时注意：

    神器、生物、法术共用一套编号（98 既是神器 Boots of Speed，也是生物 Gnoll），按编号
    反查名字必须各查各的表，不能合进一张表。
    法术卷轴的编号是 8 字节（法术号左移 32 位再加卷轴类型 0x01）。用 32 位整数读会高位
    绕回低位，Spell Scroll: Misfortune 会被错认成 Spyglass，现在走 64 位读取
    （ByteUtil.Bytoi64）。

## 发行包

两条发布命令输出到同一个目录，两个程序共用一份 H3sed.Core.dll，i18n 两边拷的文件同名同内容：

    dotnet publish src\H3sed.Gui\H3sed.Gui.csproj -c Release -o <目录>
    dotnet publish src\H3sed.Cli\H3sed.Cli.csproj -c Release -o <同一个目录>
    Copy-Item README.md <目录>\
    Compress-Archive -Path <目录> -DestinationPath h3sed-cs-1.0-win-x64.zip

压缩包内保留一层 h3sed-cs\，解压不会散一地。这是框架依赖版，包约 0.5 MB，运行需要装
.NET 9 的 Windows 桌面运行时；要免安装版，两条命令都加 -r win-x64 --self-contained，
代价是一百多 MB。打完包把 zip 解压到临时目录，在解压结果里跑 H3sed.Cli.exe langs 和
H3sed.Gui.exe --selftest 11.GM1，都应为 rc=0 并列出 215 个英雄。