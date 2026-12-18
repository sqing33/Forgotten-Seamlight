import uuid
files = ['game/Assets/StreamingAssets/Data/rooms/pastoral.ots.boss.bell-meadow.json.meta','game/Assets/StreamingAssets/Data/rooms/ink.fp.boss.blank-sheet.json.meta','game/Assets/StreamingAssets/Data/localization/wp12a.zh-Hans.json.meta']
for f in files:
    open(f,'w',encoding='utf-8',newline='').write('fileFormatVersion: 2\nguid: '+uuid.uuid4().hex+'\nDefaultImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n')
    print('meta', f)
