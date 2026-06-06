千牛工作台批量打开

可运行程序:
dist\QianNiuWorkbenchLauncher.exe

使用方式:
1. 双击 QianNiuWorkbenchLauncher.exe 打开界面。
2. 点“刷新账号”，程序只识别本机已登录的千牛账号，会自动排除 1688 工作台。
3. 勾选要打开的账号，也可以用“全选 / 清空 / 反选”批量选择。
4. 点“打开选中”，只会打开已勾选的账号。
5. 点“打开退款管理”，会用千牛协议直接打开退款管理页面。

说明:
这是单机工具，不联网，不调用外部脚本。
工具只枚举本机 AliWorkbench 进程、窗口和通知区托盘按钮，不登录账号。
退款管理入口不使用截图识别、固定屏幕坐标或鼠标点击菜单。
如果千牛协议选择器曾经勾选过“总是打开/保存这次选择”，工具会在批量打开退款管理前自动清除该默认选择，避免只打开固定一个账号。
当前使用的千牛协议入口:
aliim:invokeprotocol?action=openWebsite&param={"tab_id":2288,"url":"https://qn.taobao.com/home.html/trade-platform/refund-list"}
