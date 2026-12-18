
import uuid
files = [
 'game/Packages/com.shards.core/Tests/Enemies/WP12bBossPoolTests.cs',
 'game/Assets/Shards/Tests/WP12bBossPlayModeTests.cs',
 'game/Assets/Shards/Tests/WP12bBossRoomTests.cs',
 'game/Assets/Shards/Tests/WP12bBossRenderTests.cs',
 'game/Assets/Shards/Editor/Tests/WP12bBossAssetTests.cs',
]
for f in files:
    open(f + '.meta', 'w', encoding='utf-8', newline='').write('fileFormatVersion: 2\nguid: ' + uuid.uuid4().hex + '\n')
    print('meta', f)
