-- Takes a guest out of every queue.
-- KEYS[1] waiting guests -> their interests   KEYS[2] everyone waiting
-- ARGV[1] guest   ARGV[2] prefix of the per-interest queues

local interests = redis.call('HGET', KEYS[1], ARGV[1])
if not interests then return 0 end
for _, interest in ipairs(cjson.decode(interests)) do
  redis.call('ZREM', ARGV[2] .. interest, ARGV[1])
end
redis.call('ZREM', KEYS[2], ARGV[1])
return redis.call('HDEL', KEYS[1], ARGV[1])
