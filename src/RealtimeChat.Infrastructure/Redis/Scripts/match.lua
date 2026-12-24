-- Takes a waiting partner out of the queue, or adds the guest to it. Redis runs a script as one
-- step, so two guests can never be given the same partner.
--
-- KEYS[1] waiting guests -> their interests   KEYS[2] everyone waiting, oldest first
-- KEYS[3] when each guest was last connected
-- ARGV[1] guest   ARGV[2] prefix of the per-interest queues   ARGV[3] seconds before a guest is offline
-- ARGV[4] '1' to look for a partner, '0' to only enqueue   ARGV[5..] interests

local guest, prefix, online_seconds, find = ARGV[1], ARGV[2], tonumber(ARGV[3]), ARGV[4] == '1'
local now = tonumber(redis.call('TIME')[1])

local function remove(id)
  local interests = redis.call('HGET', KEYS[1], id)
  if not interests then return end
  for _, interest in ipairs(cjson.decode(interests)) do
    redis.call('ZREM', prefix .. interest, id)
  end
  redis.call('ZREM', KEYS[2], id)
  redis.call('HDEL', KEYS[1], id)
end

-- The guest who has waited longest and is still online. Drops anyone offline on the way.
local function take_from(queue)
  while true do
    local id = redis.call('ZRANGE', queue, 0, 0)[1]
    if not id then return nil end
    local seen = tonumber(redis.call('ZSCORE', KEYS[3], id) or 0)
    remove(id)
    redis.call('ZREM', queue, id)
    if now - seen <= online_seconds then return id end
  end
end

remove(guest)

if find then
  for i = 5, #ARGV do
    local partner = take_from(prefix .. ARGV[i])
    if partner then return partner end
  end
  local partner = take_from(KEYS[2])
  if partner then return partner end
end

local interests = {}
for i = 5, #ARGV do interests[#interests + 1] = ARGV[i] end
-- cjson writes an empty table as {}, which ipairs reads back as empty.
redis.call('HSET', KEYS[1], guest, cjson.encode(interests))
local position = redis.call('TIME')
local score = tonumber(position[1]) + tonumber(position[2]) / 1000000
redis.call('ZADD', KEYS[2], score, guest)
for _, interest in ipairs(interests) do redis.call('ZADD', prefix .. interest, score, guest) end
return nil
