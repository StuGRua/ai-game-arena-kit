export const name = 'arena-image-context';
export const inject = ['tokenMeter'];

export function apply(ctx, { sessionId }) {
  if (!sessionId) throw new Error('IMAGE_CONTEXT_SESSION_REQUIRED');
  ctx.on('agent/pre-step', ({ agent, signal }, next) => {
    if (agent.session.id === sessionId && !signal.aborted) offloadConsumedImages(agent.session, ctx.tokenMeter);
    return next();
  }, { prepend: true });
}

export function successfulImageRead(event) {
  if (event.type !== 'assistant/message' || event.data.interrupted === true) return false;
  const finish = event.data.stream?.findLast(row => row.type === 'chunk' && row.chunk?.type === 'finish');
  return ['stop', 'tool-calls'].includes(finish?.chunk.reason?.kind);
}

export function consumedImageTargets(session) {
  const nodes = [...session.surface.nodes];
  const boundary = nodes.findLast(seq => successfulImageRead(session.eventAt(seq)));
  if (boundary === undefined) return [];
  const targets = [];
  for (const seq of nodes) {
    if (seq >= boundary) continue;
    const event = session.eventAt(seq);
    if (!['user/message', 'tool/result'].includes(event.type)) continue;
    let imageIndex = 0;
    const imageIndexes = [];
    for (const block of session.deriveEventMessage(event).content) {
      if (block.type !== 'image') continue;
      if (block.offloaded !== true) imageIndexes.push(imageIndex);
      imageIndex++;
    }
    if (imageIndexes.length) targets.push({ seq, imageIndexes });
  }
  return targets;
}

const historicalImageText = '此历史消息的图像已在当时的模型请求中交付；后续请求为节省上下文省略了像素。' +
  '这条说明仅记录交付与卸载，不代表图像内容或辨认结果。此前依据图像作出的观察仍是历史记录，' +
  '不能因当前未附像素就推断当时没有收到图像；需要复核细节时，可用原回包的 image_id 回看，工作区图片可按原路径读取。';

export function offloadConsumedImages(session, tokenMeter) {
  for (const {seq, imageIndexes} of consumedImageTargets(session)) {
    const event = session.eventAt(seq);
    const original = session.deriveEventMessage(event);
    let index = 0;
    const content = original.content.map(block =>
      block.type === 'image' && imageIndexes.includes(index++) ? {type:'text', text:historicalImageText} : block);
    const message = {...original, content};
    // Use DSH's surface replacement so original attachments stay in the log and frozen requests stay immutable.
    session.append('compaction/prune', {shadowedRange:{start:seq, end:seq}, shadowedSeqs:[seq],
      shadowedTokenCount:tokenMeter.estimateMessage(original)});
    session.append(event.type, event.type === 'user/message' ? message : {...event.data, message},
      {surfaceOp:{op:'replace', startSeq:seq, endSeq:seq}, sourceEventSeqs:[seq]});
  }
}
